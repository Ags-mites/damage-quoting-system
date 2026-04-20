---
applyTo: "backend/**/*.cs"
---

> **Scope**: Se aplica a proyectos con capa backend en .NET 8+. Si el proyecto usa un lenguaje o estructura diferente, adaptar la sección de convenciones y wiring al stack real definido en esta misma instrucción.

# Instrucciones para Backend (.NET 8+)

## Arquitectura Obligatoria — 4 Proyectos Clean Architecture

TODO proyecto backend DEBE contener exactamente 4 proyectos separados:

```
.Domain/        ← Agregados, Entidades, Value Objects, Excepciones de Dominio
.Application/   ← Casos de Uso, MediatR Commands/Queries, DTOs, Validators
.Infrastructure ← EF Core DbContext, Repositories, Servicios Externos
.API/           ← Controllers ASP.NET Core, configuración HTTP
```

### Responsabilidades por Capa

- **Domain (.csproj)**
  - Agregados Raíz (obligatoria propiedad `int Version` y `DateTime LastUpdateDate`)
  - Value Objects, Child Entities
  - Domain Events
  - Business Exceptions
  - Interfaces de contrato (IRepository, IUnitOfWork) — **sin implementación**
  - **PROHIBIDO**: Dependencias externas, EF Core, cualquier NuGet de infraestructura

- **Application (.csproj)**
  - MediatR Commands & Queries
  - Command/Query Handlers
  - DTOs normalizados (Create*, Update*, Response*)
  - FluentValidation validators
  - AutoMapper profiles
  - **PROHIBIDO**: Controllers, DbContext, acceso directo a DB

- **Infrastructure (.csproj)**
  - EF Core DbContext y Migrations
  - Implementación de Repositories
  - Servicios externos (HttpClient, colas, cache)
  - EntityConfiguration (OnModelCreating)
  - **PROHIBIDO**: Controllers, DTOs, lógica de negocio

- **API (.csproj)**
  - ASP.NET Core Controllers
  - Program.cs (Dependency Injection wiring)
  - Middleware
  - **PROHIBIDO**: Lógica de negocio, acceso a DB

### Flujo de Datos (Inmutable)
```
HTTP → Controller → MediatR Command → Handler → Domain (Aggregate Root) 
                                            ↓
                                      Repository → DbContext → BD
                                            ↓
                                      MediatR Response → DTO → HTTP 200/201
```

## Entidad Quote — Aggregate Root Obligatorio

Toda entidad `Quote` (en proyectos de presupuestos/cotizaciones) DEBE tener:

```csharp
namespace MyProject.Domain.Quotes;

public sealed class Quote
{
    public string Id { get; private set; }
    public int Version { get; private set; }
    public DateTime createdAt { get; private set; }    // camelCase
    public DateTime updatedAt { get; private set; }
    public string ClientId { get; private set; }
    public decimal TotalAmount { get; private set; }
    public QuoteStatus Status { get; private set; }
    
    private Quote() { }  // EF Core
    
    public static Quote Create(string clientId, decimal amount)
    {
        var quote = new Quote
        {
            Id = Guid.NewGuid().ToString(),
            ClientId = clientId,
            TotalAmount = amount,
            Version = 1,
            createdAt = DateTime.UtcNow,
            updatedAt = DateTime.UtcNow,
            Status = QuoteStatus.Draft
        };
        return quote;
    }
    
    public void UpdateAmount(decimal newAmount)
    {
        TotalAmount = newAmount;
        Version++;                      // ← Incrementar SIEMPRE
        updatedAt = DateTime.UtcNow;   // ← Actualizar SIEMPRE
    }
}
```

**Regla Bloqueante**: Sin `Version` + `created_at` + `updated_at` = RECHAZADO en Code Review.

## Inyección de Dependencias — ASP.NET Core + Primary Constructors (C# 12)

```csharp
// ✅ CORRECTO — Primary Constructor Injection (C# 12)
namespace MyProject.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class QuotesController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreateQuote([FromBody] CreateQuoteCommand cmd)
    {
        var result = await mediator.Send(cmd);
        return CreatedAtAction(nameof(GetQuote), new { id = result.Id }, 
            new { data = result, timestamp = DateTime.UtcNow });
    }
}

// En Program.cs:
var builder = WebApplicationBuilder.CreateBuilder(args);

builder.Services
    .AddScoped<IQuoteRepository, QuoteRepository>()
    .AddScoped<IMediator, Mediator>()
    .AddControllers();

var app = builder.Build();
app.MapControllers();
app.Run();
```

❌ PROHIBIDO: Instanciar servicios/repos DENTRO del controller.  
❌ PROHIBIDO: DI manual — siempre via `Program.cs`.  
❌ PROHIBIDO: Lógica de negocio en controllers.  
❌ PROHIBIDO: Constructor injection tradicional (C# 11 style) — usar Primary Constructor.

## Code-First EF Core — Estándar Innegociable

**REGLA ORO**: Cualquier cambio en la base de datos (columnas, relaciones, índices) se define EXCLUSIVAMENTE a través de clases de C# en Domain + Infrastructure.

❌ **PROHIBIDO ABSOLUTAMENTE**:
- Modificar BD directamente (scripts SQL manuales)
- Cambiar schema sin actualizar clases de Domain
- Crear columnas sin corresponder a propiedades de Entity

✅ **PROCESO OBLIGATORIO**:

1. **Modificar Entity en Domain/**
   ```csharp
   namespace MyProject.Domain.Quotes;
   
   public sealed class Quote
   {
       public string Id { get; private set; }
       public int Version { get; private set; }
       public DateTime createdAt { get; private set; }      // camelCase
       public DateTime updatedAt { get; private set; }      // camelCase
       public string ClientId { get; private set; }
       public decimal TotalAmount { get; private set; }
       public string? Notes { get; private set; }            // NEW COLUMN
       
       public void AddNotes(string notes)
       {
           Notes = notes;
           Version++;
           updatedAt = DateTime.UtcNow;
       }
   }
   ```

2. **Crear IEntityTypeConfiguration<Quote> en Infrastructure/**
   ```csharp
   namespace MyProject.Infrastructure.Persistence.Configurations;
   
   public class QuoteConfiguration : IEntityTypeConfiguration<Quote>
   {
       public void Configure(EntityTypeBuilder<Quote> builder)
       {
           builder.HasKey(q => q.Id);
           
           builder.Property(q => q.Version)
               .IsRequired()
               .HasDefaultValue(1);
           
           builder.Property(q => q.createdAt)
               .IsRequired()
               .HasColumnName("createdAt");
           
           builder.Property(q => q.updatedAt)
               .IsRequired()
               .HasColumnName("updatedAt")
               .IsConcurrencyToken();
           
           builder.Property(q => q.Notes)
               .HasMaxLength(500)
               .HasColumnName("notes");  // NEW COLUMN MAPPING
       }
   }
   ```

3. **Registrar en DbContext**
   ```csharp
   public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
   {
       public DbSet<Quote> Quotes => Set<Quote>();
       
       protected override void OnModelCreating(ModelBuilder modelBuilder)
       {
           modelBuilder.ApplyConfiguration(new QuoteConfiguration());
           // ... otras configuraciones
       }
   }
   ```

4. **Crear Migration**
   ```bash
   dotnet ef migrations add AddQuoteNotes
   dotnet ef database update
   ```

**Verificación**: Comando `dotnet ef migrations list` DEBE mostrar migration pendiente tras cambiar Entity.

## Convenciones de Código — C# 12 (Obligatorio)

- **File-scoped namespaces**: `namespace MyProject.Application.Services;`
- **Primary Constructors**: `public class Service(IRepository repo) { }` (obligatorio en handlers/controllers)
- **Métodos del DB**: siempre `async Task<T>` (no síncronos)
- **Naming**: PascalCase (clases, métodos, propiedades), snake_case (columnas DB: created_at, updated_at)
- **Controllers**: retornan `IActionResult` (200/201/400/404/409)
- **Nullable Reference Types**: `#nullable enable` debut de cada archivo
- **Agregados**: `sealed class AggregateRoot` con métodos privados para cambios de estado
- **Eventos de Dominio**: `record DomainEvent(DateTime OccurredAt);` inmutables

## Agregar Nuevos Endpoints

Para agregar un nuevo endpoint:
1. Crear Entity y Interfaces en `Domain/` (IRepository, specifications)
2. Crear Repository en `Infrastructure/Repositories/` (implementar IRepository)
3. Crear Application Service en `Application/Services/`
4. Crear Controller en `Presentation/Controllers/`
5. Registrar en `Program.cs`: `builder.Services.AddScoped<IRepository, Repository>()`
6. Seguir inyección de dependencias por constructor

> Toda implementación DEBE cumplir con los 4 proyectos obligatorios. Ver `[[specs/<feature>.spec.md]]` para requerimientos específicos de cada agregado.

## Estándar HTTP API — RFC 9457 + Envelope JSON

### Éxito (200/201)
```json
{
  "data": {
    "id": "quote-123",
    "clientId": "client-456",
    "totalAmount": 5000.00
  },
  "timestamp": "2025-01-15T10:30:00Z"
}
```

### Error (400/404/409)
```json
{
  "type": "https://api.example.com/errors/concurrency-error",
  "title": "Conflict — Quote version mismatch",
  "status": 409,
  "detail": "Expected version 3, got version 2",
  "instance": "/api/quotes/quote-123"
}
```

**Implementación**:
```csharp
[ApiController]
public class QuotesController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreateQuote([FromBody] CreateQuoteCommand cmd)
    {
        var result = await mediator.Send(cmd);
        return CreatedAtAction(nameof(GetQuote), new { id = result.Id }, 
            new { data = result, timestamp = DateTime.UtcNow });
    }
    
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateQuote(string id, [FromBody] UpdateQuoteCommand cmd)
    {
        try 
        {
            var result = await mediator.Send(cmd);
            return Ok(new { data = result, timestamp = DateTime.UtcNow });
        }
        catch (ConcurrencyException ex)
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://api.example.com/errors/concurrency-error",
                Title = "Version conflict",
                Status = 409,
                Detail = ex.Message
            });
        }
    }
}
```

## Prohibiciones Arquitectónicas — Innegociables

❌ Exponer DbContext en servicios o controllers (solo en Repository via IEntityTypeConfiguration).  
❌ Lógica de negocio en controllers.  
❌ Métodos síncronos que acceden a DB (siempre `async Task<T>`).  
❌ Mezclar ORM concerns en Domain Entities.  
❌ Operaciones de datos fuera del patrón Repository.  
❌ Usar Firebase auth o tokens en backend (usar JWT/OAuth en middleware).  
❌ Versión de agregado que no incrementa ante cambios.  
❌ Cambiar BD directamente sin actualizar clases de Domain (Code-First violado).  
❌ Timestamps que NO sean snake_case en BD (created_at, updated_at, deleted_at).  
❌ Constructor injection tradicional — USAR primary constructors (C# 12).  

**Consecuencia**: PR rechazado automáticamente en Code Review.

---

---

## Validación en Code Review

**Un PR se rechaza si:**
- ❌ No tiene los 4 proyectos separados
- ❌ Domain depende de infraestructura (EF, HttpClient, etc.)
- ❌ Agregado Root sin `Version` o sin `LastUpdateDate`
- ❌ Controller con lógica de negocio
- ❌ Respuestas que no siguen RFC 9457 + envelope
- ❌ Tests con cobertura < 80%
- ❌ Métodos async sin `await`

> Para código limpio, SOLID, seguridad y observabilidad, ver `[[docs/lineamientos/dev-guidelines.md]]`.
