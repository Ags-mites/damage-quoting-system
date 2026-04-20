---
name: implement-backend
description: Implementa un feature completo en el backend con Clean Architecture .NET 8+. Requiere spec con status APPROVED en .github/specs/.
argument-hint: "<nombre-feature>"
---

# Implement Backend — .NET 8+ Clean Architecture

## Prerequisitos
1. **Leer spec**: [[specs/<feature>.spec.md]] — sección 2 (entidades, agregados, interfaces)
2. **Stack & Arquitectura**: [[instructions/backend.instructions.md]] (aplicable a proyectos .NET)
3. **Directrices generales**: [[docs/lineamientos/dev-guidelines.md]]

---

## Algoritmo de Implementación

### Paso 1: Análisis de Dependencias
- Identificar entidades raíz (Aggregate Roots) del spec
- Listar Value Objects y sus propiedades
- Mapear dependencias entre agregados
- Identificar externos: APIs, colas, eventos de dominio
- **Salida**: lista de archivos `.cs` a crear por capa

### Paso 2: Modelado de Dominio — Aserciones Arquitectónicas
Crear carpeta `src/Domain/<Feature>/` con:
- **Entities**: Aggregate Root + Child Entities (inmutable en propiedades de valor)
- **Value Objects**: Tipos primitivos enriquecidos (ej: `Email`, `Money`)
- **Domain Events**: Cambios relevantes que deben publicarse
- **Exceptions**: Errores de negocio (`DomainException`, subclases específicas)
- **Interfaces** (Repository): Contrato sin dependencia de DB

**Validador de Agregado — Obligatorio**:
```csharp
// ✅ CORRECTO: Aggregate Root con Version y createdAt/updatedAt (camelCase)
public sealed class Quote
{
    public string Id { get; private set; }
    public int Version { get; private set; }              // ← Concurrencia
    public DateTime createdAt { get; private set; }       // ← Auditoría
    public DateTime updatedAt { get; private set; }       // ← Auditoría
    public string ClientId { get; private set; }
    public decimal Amount { get; private set; }
    
    public void UpdateAmount(decimal newAmount)
    {
        Amount = newAmount;
        Version++;                           // ← Incremento OBLIGATORIO
        updatedAt = DateTime.UtcNow;         // ← Actualización OBLIGATORIA
    }
}

// ❌ RECHAZADO EN CODE REVIEW: Sin Version o createdAt/updatedAt
public class Quote
{
    public string Id { get; set; }
    public decimal Amount { get; set; }
    // Falta: Version, createdAt, updatedAt → No pasa validación de agregado
}
```

**Regla Bloqueante**: Si un agregado no gestiona su propia consistencia (no incrementa Version, no audita createdAt/updatedAt en camelCase), la implementación se rechaza.

### Paso 3: Commands de Creación — Idempotencia Obligatoria

Todo comando `Create*` DEBE implementar verificación de duplicados antes de persistir:

```csharp
// Application/Quotes/Commands/CreateQuoteHandler.cs
public class CreateQuoteCommandHandler : ICommandHandler<CreateQuoteCommand, QuoteResponse>
{
    private readonly IQuoteRepository _quoteRepo;
    private readonly IMediator _mediator;
    
    public async Task<QuoteResponse> Handle(CreateQuoteCommand cmd, CancellationToken ct)
    {
        // 1. VERIFICAR DUPLICADO — idempotencia
        var existingQuote = await _quoteRepo.GetByClientAndAmountAsync(
            cmd.ClientId, 
            cmd.Amount, 
            ct
        );
        if (existingQuote != null)
        {
            return _mapper.Map<QuoteResponse>(existingQuote);  // Retornar el existente
        }
        
        // 2. CREAR EL AGREGADO
        var quote = Quote.Create(cmd.ClientId, cmd.Amount);
        
        // 3. PERSISTIR
        await _quoteRepo.CreateAsync(quote, ct);
        
        // 4. PUBLICAR EVENTOS
        foreach (var evt in quote.DomainEvents)
        {
            await _mediator.Publish(evt, ct);
        }
        
        return _mapper.Map<QuoteResponse>(quote);
    }
}

// Domain/Quotes/IQuoteRepository.cs
public interface IQuoteRepository
{
    Task<Quote?> GetByClientAndAmountAsync(string clientId, decimal amount, CancellationToken ct);
    Task CreateAsync(Quote quote, CancellationToken ct);
}
```

**Ejemplo de Idempotencia en Acción**:
```
Request 1: POST /quotes { clientId: "C1", amount: 5000 }
  → Quote creada: { Id: "Q1", Version: 1 }
  → HTTP 201

Request 2: POST /quotes { clientId: "C1", amount: 5000 }  (mismos datos)
  → Se detecta duplicado
  → Retorna Quote existente: { Id: "Q1", Version: 1 }
  → HTTP 200 (idempotente, no 201)
```

**Regla Bloqueante**: Comandos de creación sin verificación de duplicados se rechazan en CR.

### Paso 4: Infraestructura
Crear carpeta `src/Infrastructure/<Feature>/` con:
- **Repositories**: Implementación de interfaces del dominio (acceso a Entity Framework Core)
- **Services**: Integraciones externas (HttpClient, colas, cache)
- **DbContext**: Si es necesario, configuración específica de EF Core

### Paso 5: Exposición API
- **Controllers**: ASP.NET Core Controllers en `src/Presentation/Controllers/`
- **DI en Program.cs**: Registrar todas las dependencias
- **Rutas**: RESTful endpoints con validación de entrada

### Paso 5bis: IEntityTypeConfiguration<T> Mapping (Code-First Obligatorio)

**Mandatorio para TODA entidad modificada o nueva**:

Para cada agregado en `Domain/<Feature>/`, DEBE existir una configuración en `Infrastructure/<Feature>/Persistence/`:

```csharp
// ✅ OBLIGATORIO: Infrastructure/Persistence/Configurations/QuoteConfiguration.cs
namespace Infrastructure.Persistence.Configurations;

public class QuoteConfiguration : IEntityTypeConfiguration<Quote>
{
    public void Configure(EntityTypeBuilder<Quote> builder)
    {
        // Clave primaria
        builder.HasKey(q => q.Id);
        builder.Property(q => q.Id)
            .HasColumnName("id");
        
        // Propiedades requeridas
        builder.Property(q => q.ClientId)
            .IsRequired()
            .HasMaxLength(100)
            .HasColumnName("client_id");
        
        builder.Property(q => q.Amount)
            .IsRequired()
            .HasColumnType("decimal(18,2)")
            .HasColumnName("amount");
        
        // TIMESTAMPS OBLIGATORIOS — camelCase
        builder.Property(q => q.createdAt)
            .IsRequired()
            .HasColumnName("createdAt");
        
        builder.Property(q => q.updatedAt)
            .IsRequired()
            .HasColumnName("updatedAt")
            .IsConcurrencyToken();  // ← Para optimistic locking con Version
        
        // Versionado (concurrencia optimista)
        builder.Property(q => q.Version)
            .IsConcurrencyToken()
            .HasColumnName("version");
        
        // Soft Delete (si aplica)
        builder.Property(q => q.deletedAt)
            .HasColumnName("deletedAt");
        
        // Índices
        builder.HasIndex(q => q.ClientId)
            .HasDatabaseName("idx_quote_client_id");
    }
}
```

**Registro en DbContext** (Infrastructure/AppDbContext.cs):

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    modelBuilder.ApplyConfiguration(new QuoteConfiguration());
    // Aplicar TODO IEntityTypeConfiguration<T>
    // NO mapeos inline en OnModelCreating
    
    base.OnModelCreating(modelBuilder);
}
```

**Regla Bloqueante**:
- ❌ PR rechazado: Entidad modificada sin IEntityTypeConfiguration<T>
- ❌ PR rechazado: Timestamps que no sean `createdAt`, `updatedAt` en camelCase
- ❌ PR rechazado: Entidad sin mapearse en AppDbContext
- ✅ PR aprobado: TODO IEntityTypeConfiguration<T> + migration generada

**Workflow Obligatorio**:
1. Modificar/crear clase `Quote` en Domain
2. Crear `QuoteConfiguration : IEntityTypeConfiguration<Quote>`
3. Registrar en `AppDbContext.OnModelCreating()`
4. Ejecutar: `dotnet ef migrations add AddOrUpdateQuote`
5. No modificar migration — debe ser autogenerada

---

## Estructura de Carpetas (Estándar)

```
src/
├── Domain/
│   └── <Feature>/
│       ├── <AggregateRoot>.cs         # Raíz del agregado
│       ├── <ChildEntity>.cs           # Entidades hijo
│       ├── <ValueObject>.cs           # Objetos de valor
│       ├── <FeatureException>.cs      # Excepciones de dominio
│       ├── I<Feature>Repository.cs    # Interfaz (sin EF)
│       └── <DomainEvent>.cs           # Eventos
├── Application/
│   └── <Feature>/
│       ├── Commands/
│       │   ├── Create<Feature>Command.cs
│       │   ├── Update<Feature>Command.cs
│       │   └── ...Handlers.cs
│       ├── Queries/
│       │   ├── Get<Feature>ByIdQuery.cs
│       │   └── ...Handlers.cs
│       ├── DTOs/
│       │   ├── Create<Feature>Dto.cs
│       │   ├── <Feature>ResponseDto.cs
│       │   └── ...
│       ├── Validators/
│       │   ├── Create<Feature>Validator.cs
│       │   └── ...
│       └── Profiles/
│           └── <Feature>MappingProfile.cs
├── Infrastructure/
│   └── <Feature>/
│       ├── Repositories/
│       │   └── <Feature>Repository.cs
│       ├── Services/
│       │   └── <ExternalService>.cs
│       └── Persistence/
│           └── Configurations/
│               └── <Feature>Configuration.cs     # ← IEntityTypeConfiguration<T>
└── Presentation/
    └── Controllers/
        └── <Feature>Controller.cs>
```

---

## Responsabilidades por Capa

| Capa | Archivo | Responsabilidad |
|------|---------|-----------------|
| **Domain** | `<Aggregate>.cs` | Lógica de negocio pura, reglas invariantes, eventos |
| **Domain** | `I<Feature>Repository.cs` | Interfaz de persistencia (sin DB) |
| **Domain** | `<DomainException>.cs` | Errores de dominio tipados |
| **Application** | `<Command>Handler.cs` | Orquestación de escritura, validación, transacciones |
| **Application** | `<Query>Handler.cs` | Orquestación de lectura, proyecciones |
| **Application** | `<Dto>.cs` | Serialización/deserialización HTTP |
| **Application** | `<Validator>.cs` | Reglas de entrada (FluentValidation) |
| **Application** | `<Mapping>.cs` | Mapeo Dto ↔ Entity (AutoMapper) |
| **Infrastructure** | `<Repository>.cs` | Acceso EF Core, queries optimizadas |
| **Infrastructure** | `<ExternalService>.cs` | Integraciones HTTP, eventos externos |
| **Presentation** | `<Controller>.cs` | Routing HTTP, model binding, respuestas REST |
| **Presentation** | `Program.cs` | Registro DI y pipeline middleware |

---

## Patrones de Código C#: Clean Architecture

> **Ver referencia completa**: [[patterns.cs]](patterns.cs)
> 
> El archivo `patterns.cs` contiene implementaciones de ejemplo para las **9 capas** del stack .NET:
> 1. **Domain** → Value Objects, Aggregate Root con `Version`, Excepciones, Domain Events
> 2. **Domain** → Repository Interface (sin EF)
> 3. **Application** → DTOs (Records)
> 4. **Application** → Commands, Queries, Validators (FluentValidation)
> 5. **Application** → Handlers (MediatR)
> 6. **Application** → AutoMapper Profiles
> 7. **Infrastructure** → EF Core Repository
> 8. **Infrastructure** → Entity Configuration (concurrency)
> 9. **Presentation** → Controller, Program.cs (DI completo)

**Abre `patterns.cs` para aprender:**
- Cómo estructurar un Aggregate Root con lógica de dominio inmutable
- Cómo implementar excepciones tipadas
- Cómo usar MediatR para separar Commands (escritura) y Queries (lectura)
- Cómo configurar validación con FluentValidation
- Cómo mapear DTOs con AutoMapper
- Cómo registrar todas las dependencias en `Program.cs`

---

## Estándares de Código C# (Resumen Rápido)

| Estándar | ✅ Correcto | ❌ Evitar |
|----------|-----------|---------|
| **Namespaces** | File-scoped: `namespace Domain.Features;` | Nested: `namespace Project.Domain { }` |
| **Constructores** | Primary: `class Svc(IRepo repo)` | Manual: `public Svc(IRepo r) => _r = r;` |
| **DTOs** | `record Dto(string Name)` | `class Dto { set; get; }` (mutable) |
| **Async** | `async Task<T> GetAsync()` | `.Result` / `.Wait()` (deadlock) |
| **Excepciones** | `throw new InvalidEmailException()` | `throw new Exception()` |
| **Persistencia** | `SaveChangesAsync(ct)` | Operaciones síncronas |
| **Versión** | `int Version { get; private set; }` | Olvidar concurrencia optimista |

---

## Validación de Completitud de la Skill

| Criterio | ✅ Validar |
|----------|----------|
| **Code-First EF Core** | TODA entidad tiene su `IEntityTypeConfiguration<T>` en Infrastructure/Persistence/Configurations/ |
| **Timestamps Obligatorios** | Entidad tiene `created_at` (DateTime) y `updated_at` (DateTime) en snake_case |
| **Concurrencia Optimista** | Entidad tiene propiedad `Version` incrementada en cada cambio + IsConcurrencyToken en Config |
| **DbContext Registration** | Todas las configuraciones aplicadas vía `modelBuilder.ApplyConfiguration<T>()` |
| **Desacoplamiento** | Repositorio implementa interfaz del dominio (sin EF en Domain/) |
| **Inyección de Dependencias** | Todas las dependencias vía Primary Constructor o DI en Program.cs |
| **Validación de Entrada** | FluentValidation en Handler o Controller |
| **Mapeo Dto → Entity** | AutoMapper profile registrado en DI |
| **Transacciones** | SaveChangesAsync dentro del handler |
| **Eventos de Dominio** | Publicados vía MediatR después de persistencia |
| **Naming Convenciones** | PascalCase (tipos), camelCase (variables), snake_case (BD) |
| **Testing Ready** | Interfaces en dominio, mocks inyectables en handlers |

---

## Orden de Ejecución

1. **Domain**: Entidades, Value Objects, Interfaces
2. **Application**: DTOs, Commands/Queryies, Validators, Handlers
3. **Infrastructure**: Repositories, EF Configuration
4. **Presentation**: Controllers
5. **Program.cs**: Registrar DI + middleware

---

## Restricciones

- Todos los archivos `.cs` en `src/` (siguiendo estructura)
- Usar `async/await` en todas las operaciones I/O
- Registrar nuevos servicios en `Program.cs`
- No generar tests (responsabilidad de [[agents/test-engineer-backend.agent.md]])
- No modificar frontend
- No usar `static` en servicios (evita inyección de dependencias)
