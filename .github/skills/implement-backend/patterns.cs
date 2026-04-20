/*
 * patterns.cs — Patrones de referencia para el agente Backend Developer en .NET 8+
 * Este archivo NO se ejecuta directamente. Es una referencia para que el agente
 * genere código consistente con la arquitectura Clean del proyecto.
 * 
 * Uso: Cuando generes una feature nueva, sigue estos patrones para cada capa.
 */

// ─── DOMAIN LAYER: VALUE OBJECT ──────────────────────────────────────────────
namespace Domain.Features;

/// <summary>
/// Value Object inmutable — encapsula lógica de un concepto de dominio.
/// </summary>
public record Email
{
    private Email(string value) => Value = value;

    public string Value { get; }

    public static Email Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.Contains("@"))
            throw new InvalidEmailException("Email format is invalid");
        
        return new Email(value);
    }

    public override string ToString() => Value;
}

// ─── DOMAIN LAYER: AGGREGATE ROOT ───────────────────────────────────────────
namespace Domain.Features;

/// <summary>
/// Agregado raíz — contiene toda la lógica de cambios y validaciones de negocio.
/// - Constructor privado para factory method
/// - Propiedades mutables solo via métodos de dominio
/// - Version para concurrencia optimista
/// </summary>
public class Feature
{
    // Constructores
    private Feature() { } // Para EF Core

    public Feature(string uid, string name, string description)
    {
        Uid = uid;
        Name = name;
        Description = description;
        CreatedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
        Version = 0;

        RaiseDomainEvent(new FeatureCreatedEvent(uid, name));
    }

    // Propiedades de identidad
    public string Uid { get; private set; }
    public string Name { get; private set; }
    public string Description { get; private set; }
    public bool IsArchived { get; private set; }

    // Propiedades de auditoría
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public int Version { get; private set; } // ← Obligatorio para concurrencia optimista

    // Eventos de dominio
    private readonly List<IDomainEvent> _domainEvents = [];
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    // Métodos de negocio
    public void UpdateDetails(string name, string description)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidFeatureDetailsException("Name cannot be empty");

        Name = name;
        Description = description;
        UpdatedAt = DateTime.UtcNow;
        Version++;

        RaiseDomainEvent(new FeatureUpdatedEvent(Uid, name));
    }

    public void Archive()
    {
        if (IsArchived)
            throw new FeatureAlreadyArchivedException("Feature is already archived");

        IsArchived = true;
        UpdatedAt = DateTime.UtcNow;
        Version++;

        RaiseDomainEvent(new FeatureArchivedEvent(Uid));
    }

    // Métodos privados de dominio
    private void RaiseDomainEvent(IDomainEvent @event) => _domainEvents.Add(@event);

    public void ClearDomainEvents() => _domainEvents.Clear();
}

// ─── DOMAIN LAYER: EXCEPTIONS ───────────────────────────────────────────────
namespace Domain.Features.Exceptions;

public abstract class DomainException(string message) : Exception(message);

public class InvalidFeatureDetailsException(string message) : DomainException(message);

public class FeatureAlreadyArchivedException(string message) : DomainException(message);

public class InvalidEmailException(string message) : DomainException(message);

// ─── DOMAIN LAYER: DOMAIN EVENTS ────────────────────────────────────────────
namespace Domain.Events;

public interface IDomainEvent
{
    DateTime OccurredAt { get; }
    string AggregateId { get; }
}

public record FeatureCreatedEvent(string FeatureId, string Name) : IDomainEvent
{
    public DateTime OccurredAt { get; } = DateTime.UtcNow;
    public string AggregateId => FeatureId;
}

public record FeatureUpdatedEvent(string FeatureId, string NewName) : IDomainEvent
{
    public DateTime OccurredAt { get; } = DateTime.UtcNow;
    public string AggregateId => FeatureId;
}

public record FeatureArchivedEvent(string FeatureId) : IDomainEvent
{
    public DateTime OccurredAt { get; } = DateTime.UtcNow;
    public string AggregateId => FeatureId;
}

// ─── DOMAIN LAYER: REPOSITORY INTERFACE (sin EF) ─────────────────────────────
namespace Domain.Features.Repositories;

/// <summary>
/// Interfaz de persistencia — NO debe referenciar Entity Framework.
/// Es la especificación que la capa de aplicación necesita.
/// </summary>
public interface IFeatureRepository
{
    Task<Feature?> GetByUidAsync(string uid, CancellationToken ct);
    Task<List<Feature>> GetAllAsync(CancellationToken ct);
    Task AddAsync(Feature feature, CancellationToken ct);
    Task UpdateAsync(Feature feature, CancellationToken ct);
    Task DeleteAsync(string uid, CancellationToken ct);
}

// ─── APPLICATION LAYER: DTOs ────────────────────────────────────────────────
namespace Application.Features.DTOs;

/// <summary>
/// DTOs como records para inmutabilidad y comparación estructural.
/// </summary>
public record CreateFeatureDto(string Name, string Description);

public record UpdateFeatureDto(string Name, string Description);

public record FeatureResponseDto(
    string Uid,
    string Name,
    string Description,
    bool IsArchived,
    DateTime CreatedAt,
    int Version);

// ─── APPLICATION LAYER: COMMANDS ────────────────────────────────────────────
namespace Application.Features.Commands;

using MediatR;

/// <summary>
/// Comando: petición de escritura.
/// </summary>
public record CreateFeatureCommand(string Uid, string Name, string Description)
    : IRequest<FeatureResponseDto>;

public record UpdateFeatureCommand(string Uid, string Name, string Description)
    : IRequest<FeatureResponseDto>;

public record ArchiveFeatureCommand(string Uid) : IRequest<FeatureResponseDto>;

// ─── APPLICATION LAYER: COMMAND HANDLERS ────────────────────────────────────
namespace Application.Features.Handlers;

using MediatR;
using Domain.Features;
using Domain.Features.Repositories;
using Application.Features.DTOs;
using Application.Features.Commands;
using AutoMapper;

/// <summary>
/// Handler: lógica de orquestación para crear un Feature.
/// - Instancia el agregado
/// - Persiste cambios
/// - Publica eventos
/// - Convierte a DTO
/// </summary>
public class CreateFeatureHandler(
    IFeatureRepository repository,
    IMapper mapper,
    IPublisher publisher) : IRequestHandler<CreateFeatureCommand, FeatureResponseDto>
{
    private readonly IFeatureRepository _repository = repository;
    private readonly IMapper _mapper = mapper;
    private readonly IPublisher _publisher = publisher;

    public async Task<FeatureResponseDto> Handle(
        CreateFeatureCommand request,
        CancellationToken cancellationToken)
    {
        var feature = new Feature(request.Uid, request.Name, request.Description);

        await _repository.AddAsync(feature, cancellationToken);

        var domainEvents = feature.DomainEvents.ToList();
        feature.ClearDomainEvents();

        foreach (var @event in domainEvents)
        {
            await _publisher.Publish(@event, cancellationToken);
        }

        return _mapper.Map<FeatureResponseDto>(feature);
    }
}

public class UpdateFeatureHandler(
    IFeatureRepository repository,
    IMapper mapper,
    IPublisher publisher) : IRequestHandler<UpdateFeatureCommand, FeatureResponseDto>
{
    private readonly IFeatureRepository _repository = repository;
    private readonly IMapper _mapper = mapper;
    private readonly IPublisher _publisher = publisher;

    public async Task<FeatureResponseDto> Handle(
        UpdateFeatureCommand request,
        CancellationToken cancellationToken)
    {
        var feature = await _repository.GetByUidAsync(request.Uid, cancellationToken);
        if (feature == null)
            throw new KeyNotFoundException($"Feature not found: {request.Uid}");

        feature.UpdateDetails(request.Name, request.Description);

        await _repository.UpdateAsync(feature, cancellationToken);

        var domainEvents = feature.DomainEvents.ToList();
        feature.ClearDomainEvents();

        foreach (var @event in domainEvents)
        {
            await _publisher.Publish(@event, cancellationToken);
        }

        return _mapper.Map<FeatureResponseDto>(feature);
    }
}

// ─── APPLICATION LAYER: QUERIES ─────────────────────────────────────────────
namespace Application.Features.Queries;

using MediatR;
using Application.Features.DTOs;

public record GetFeatureByUidQuery(string Uid) : IRequest<FeatureResponseDto?>;

public record GetAllFeaturesQuery : IRequest<List<FeatureResponseDto>>;

// ─── APPLICATION LAYER: QUERY HANDLERS ──────────────────────────────────────
namespace Application.Features.Handlers;

using MediatR;
using Domain.Features.Repositories;
using Application.Features.DTOs;
using Application.Features.Queries;
using AutoMapper;

public class GetFeatureByUidHandler(
    IFeatureRepository repository,
    IMapper mapper) : IRequestHandler<GetFeatureByUidQuery, FeatureResponseDto?>
{
    private readonly IFeatureRepository _repository = repository;
    private readonly IMapper _mapper = mapper;

    public async Task<FeatureResponseDto?> Handle(
        GetFeatureByUidQuery request,
        CancellationToken cancellationToken)
    {
        var feature = await _repository.GetByUidAsync(request.Uid, cancellationToken);
        return feature == null ? null : _mapper.Map<FeatureResponseDto>(feature);
    }
}

public class GetAllFeaturesHandler(
    IFeatureRepository repository,
    IMapper mapper) : IRequestHandler<GetAllFeaturesQuery, List<FeatureResponseDto>>
{
    private readonly IFeatureRepository _repository = repository;
    private readonly IMapper _mapper = mapper;

    public async Task<List<FeatureResponseDto>> Handle(
        GetAllFeaturesQuery request,
        CancellationToken cancellationToken)
    {
        var features = await _repository.GetAllAsync(cancellationToken);
        return _mapper.Map<List<FeatureResponseDto>>(features);
    }
}

// ─── APPLICATION LAYER: VALIDATORS ──────────────────────────────────────────
namespace Application.Features.Validators;

using FluentValidation;
using Application.Features.Commands;

public class CreateFeatureValidator : AbstractValidator<CreateFeatureCommand>
{
    public CreateFeatureValidator()
    {
        RuleFor(x => x.Uid)
            .NotEmpty().WithMessage("Uid is required");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Name is required")
            .MaximumLength(100).WithMessage("Name cannot exceed 100 characters");

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description cannot exceed 500 characters");
    }
}

public class UpdateFeatureValidator : AbstractValidator<UpdateFeatureCommand>
{
    public UpdateFeatureValidator()
    {
        RuleFor(x => x.Uid)
            .NotEmpty().WithMessage("Uid is required");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Name is required")
            .MaximumLength(100).WithMessage("Name cannot exceed 100 characters");
    }
}

// ─── APPLICATION LAYER: AUTO MAPPER ─────────────────────────────────────────
namespace Application.Features.Profiles;

using AutoMapper;
using Domain.Features;
using Application.Features.DTOs;

public class FeatureMappingProfile : Profile
{
    public FeatureMappingProfile()
    {
        CreateMap<Feature, FeatureResponseDto>()
            .ForMember(dest => dest.Uid, opt => opt.MapFrom(src => src.Uid))
            .ForMember(dest => dest.Name, opt => opt.MapFrom(src => src.Name))
            .ForMember(dest => dest.Description, opt => opt.MapFrom(src => src.Description))
            .ForMember(dest => dest.IsArchived, opt => opt.MapFrom(src => src.IsArchived))
            .ForMember(dest => dest.CreatedAt, opt => opt.MapFrom(src => src.CreatedAt))
            .ForMember(dest => dest.Version, opt => opt.MapFrom(src => src.Version));
    }
}

// ─── INFRASTRUCTURE LAYER: REPOSITORY (EF Core) ──────────────────────────────
namespace Infrastructure.Features.Repositories;

using Microsoft.EntityFrameworkCore;
using Domain.Features;
using Domain.Features.Repositories;

/// <summary>
/// Implementación concreta con Entity Framework Core.
/// - Maneja SaveChangesAsync
/// - Optimistic concurrency con RowVersion (SQL Server) o Version (otros)
/// </summary>
public class FeatureRepository(ApplicationDbContext context) : IFeatureRepository
{
    private readonly ApplicationDbContext _context = context;

    public async Task<Feature?> GetByUidAsync(string uid, CancellationToken ct)
        => await _context.Features
            .FirstOrDefaultAsync(f => f.Uid == uid, cancellationToken: ct);

    public async Task<List<Feature>> GetAllAsync(CancellationToken ct)
        => await _context.Features
            .Where(f => !f.IsArchived)
            .ToListAsync(cancellationToken: ct);

    public async Task AddAsync(Feature feature, CancellationToken ct)
    {
        _context.Features.Add(feature);
        await _context.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Feature feature, CancellationToken ct)
    {
        _context.Features.Update(feature);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new InvalidOperationException(
                "The feature was modified by another user. Please refresh and try again.", ex);
        }
    }

    public async Task DeleteAsync(string uid, CancellationToken ct)
    {
        var feature = await GetByUidAsync(uid, ct);
        if (feature != null)
        {
            _context.Features.Remove(feature);
            await _context.SaveChangesAsync(ct);
        }
    }
}

// ─── INFRASTRUCTURE LAYER: EF CONFIGURATION ─────────────────────────────────
namespace Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Domain.Features;

public class FeatureEntityConfiguration : IEntityTypeConfiguration<Feature>
{
    public void Configure(EntityTypeBuilder<Feature> builder)
    {
        builder.HasKey(f => f.Uid);

        builder.Property(f => f.Uid)
            .HasMaxLength(36)
            .IsRequired();

        builder.Property(f => f.Name)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(f => f.Description)
            .HasMaxLength(500);

        builder.Property(f => f.IsArchived)
            .HasDefaultValue(false);

        builder.Property(f => f.CreatedAt)
            .HasDefaultValueSql("GETUTCDATE()");

        builder.Property(f => f.UpdatedAt)
            .HasDefaultValueSql("GETUTCDATE()")
            .ValueGeneratedOnAddOrUpdate();

        // Concurrencia optimista
        builder.Property(f => f.Version)
            .IsConcurrencyToken()
            .HasDefaultValue(0);

        builder.HasIndex(f => f.Name).IsUnique();
    }
}

// ─── PRESENTATION LAYER: CONTROLLER ─────────────────────────────────────────
namespace Presentation.Controllers;

using Microsoft.AspNetCore.Mvc;
using MediatR;
using Application.Features.DTOs;
using Application.Features.Commands;
using Application.Features.Queries;

[ApiController]
[Route("api/v1/[controller]")]
public class FeaturesController(IMediator mediator) : ControllerBase
{
    private readonly IMediator _mediator = mediator;

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<FeatureResponseDto>> CreateAsync(
        [FromBody] CreateFeatureDto dto,
        CancellationToken cancellationToken)
    {
        var uid = User.FindFirst("uid")?.Value ?? throw new UnauthorizedAccessException();
        var command = new CreateFeatureCommand(uid, dto.Name, dto.Description);

        var result = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(nameof(GetByIdAsync), new { uid }, result);
    }

    [HttpGet("{uid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FeatureResponseDto>> GetByIdAsync(
        string uid,
        CancellationToken cancellationToken)
    {
        var query = new GetFeatureByUidQuery(uid);
        var result = await _mediator.Send(query, cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<FeatureResponseDto>>> GetAllAsync(
        CancellationToken cancellationToken)
    {
        var query = new GetAllFeaturesQuery();
        var result = await _mediator.Send(query, cancellationToken);

        return Ok(result);
    }

    [HttpPut("{uid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FeatureResponseDto>> UpdateAsync(
        string uid,
        [FromBody] UpdateFeatureDto dto,
        CancellationToken cancellationToken)
    {
        var command = new UpdateFeatureCommand(uid, dto.Name, dto.Description);

        try
        {
            var result = await _mediator.Send(command, cancellationToken);
            return Ok(result);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }
}

// ─── PRESENTATION LAYER: DEPENDENCY INJECTION (Program.cs) ──────────────────
namespace Presentation;

using Microsoft.EntityFrameworkCore;
using MediatR;
using FluentValidation;
using AutoMapper;
using Infrastructure;
using Infrastructure.Features.Repositories;
using Domain.Features.Repositories;
using Application.Features.Validators;

public static class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplicationBuilder.CreateBuilder(args);

        // Domain & Application
        builder.Services.AddMediatR(cfg => 
            cfg.RegisterServicesFromAssembly(typeof(Program).Assembly));

        builder.Services.AddAutoMapper(typeof(Program).Assembly);

        builder.Services.AddFluentValidationAutoValidation();
        builder.Services.AddValidatorsFromAssemblyContaining(typeof(Program));

        // Infrastructure — Database
        builder.Services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(
                builder.Configuration.GetConnectionString("DefaultConnection"),
                sqlOptions => sqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelaySeconds: 10,
                    errorNumbersToAdd: null)));

        // Infrastructure — Repositories
        builder.Services.AddScoped<IFeatureRepository, FeatureRepository>();

        // Presentation
        builder.Services.AddControllers();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();

        var app = builder.Build();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.UseHttpsRedirection();
        app.UseAuthorization();
        app.MapControllers();

        app.Run();
    }
}
