---
applyTo: "backend/tests/**/*.cs,frontend/src/__tests__/**/*.{js,jsx}"
---

> **Scope**: Las reglas de backend aplican a proyectos con tests en C# (.NET 8+); las de frontend aplican a proyectos con tests en JS/JSX. En proyectos con otro stack, adaptar las herramientas y convenciones manteniendo los principios (independencia, aislamiento, AAA, cobertura ≥ 80%).

# Instrucciones para Archivos de Pruebas Unitarias

## Principios No Negociables

- **Independencia**: cada test es 100% independiente — sin estado compartido entre tests.
- **Aislamiento Total**: mockear SIEMPRE dependencias externas (DB, APIs, Firebase, eventos).
- **Patrón AAA Obligatorio**: Arrange → Act → Assert en CADA test.
- **Cobertura ≥ 80% Bloqueante**: Un PR se rechaza si la cobertura es < 80% en cualquier ruta crítica.
- **Claridad de Nombres**: nombre del test describe la función, escenario y resultado esperado.

## Backend (xUnit + Moq + FluentAssertions)

### Framework Obligatorio (No Negociable)
- **Test Framework**: ✅ xUnit (❌ NO NUnit, ❌ NO MSTest)
- **Mocking**: ✅ Moq (❌ NO NSubstitute, ❌ NO FakeItEasy)
- **Assertions**: ✅ FluentAssertions (legibilidad)

### Estructura AAA + Primary Constructors (C# 12)

```csharp
namespace MyProject.Tests.Application.Quotes;

public class CreateQuoteHandlerTests
{
    [Fact]
    public async Task CreateQuote_WithValidClient_ReturnsSuccessful()
    {
        // ARRANGE — preparar mocks y datos
        var mockRepo = new Mock<IQuoteRepository>();
        mockRepo
            .Setup(r => r.GetByClientAndAmountAsync(It.IsAny<string>(), It.IsAny<decimal>(), default))
            .ReturnsAsync((Quote?)null);  // no duplicated
        mockRepo
            .Setup(r => r.CreateAsync(It.IsAny<Quote>(), default))
            .ReturnsAsync(true);
        
        var handler = new CreateQuoteCommandHandler(mockRepo.Object);
        var cmd = new CreateQuoteCommand { ClientId = "C1", Amount = 5000m };
        
        // ACT — ejecutar bajo prueba
        var result = await handler.Handle(cmd, default);
        
        // ASSERT — verificar resultado
        result.Should().NotBeNull();
        result.ClientId.Should().Be("C1");
        result.Version.Should().Be(1);
        
        // Verificar que el repo fue llamado
        mockRepo.Verify(r => r.CreateAsync(It.IsAny<Quote>(), default), Times.Once);
    }
    
    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public async Task Handle_WithInvalidAmount_ThrowsValidationException(decimal amount)
    {
        // ARRANGE
        var mockRepo = new Mock<IQuoteRepository>();
        var handler = new CreateQuoteCommandHandler(mockRepo.Object);
        var cmd = new CreateQuoteCommand { ClientId = "C1", Amount = amount };
        
        // ACT & ASSERT
        await Assert.ThrowsAsync<ValidationException>(
            () => handler.Handle(cmd, default)
        );
    }
}
```

### Naming Convención Obligatoria

- **Test Name**: `{Método}_{Escenario}_{ResultadoEsperado}`
  - ✅ `CreateQuote_WithValidClient_ReturnsSuccess`
  - ✅ `UpdateQuote_WithStaleVersion_ThrowsConcurrencyException`
  - ❌ `Test1 `, ❌ `QuoteTest`, ❌ `CreateTest`

### Mocks: Regla de Oro

```csharp
// ❌ NUNCA HACER — tocar BD real
var dbContext = new AppDbContext();
dbContext.Quotes.Add(quote);  // PROHIBIDO

// ✅ SIEMPRE — mockear
var mockRepo = new Mock<IQuoteRepository>();
mockRepo.Setup(r => r.CreateAsync(It.IsAny<Quote>(), default)).ReturnsAsync(true);

// ❌ NUNCA — APIs reales
var response = await new HttpClient().GetAsync("https://api.example.com");

// ✅ SIEMPRE — mockear
var mockHttp = new Mock<IHttpClientFactory>();
```
      // ASSERT
      result.Should().Be(expected);
  }
  ```

## Frontend (Vitest + React Testing Library)

### Framework Obligatorio
- **Test Framework**: Vitest
- **Rendering**: React Testing Library
- **Mocking**: `vi.mock()`
- **Assertions**: `@testing-library/jest-dom`

### Estructura AAA

```jsx
describe('QuoteForm', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });
  
  it('renders submit button when form is valid', () => {
    // ARRANGE
    const mockOnSubmit = vi.fn();
    const { getByRole, getByLabelText } = render(<QuoteForm onSubmit={mockOnSubmit} />);
    
    // ACT
    const emailInput = getByLabelText(/email/i);
    const submitButton = getByRole('button', { name: /submit/i });
    
    fireEvent.change(emailInput, { target: { value: 'test@example.com' } });
    fireEvent.click(submitButton);
    
    // ASSERT
    expect(mockOnSubmit).toHaveBeenCalledWith(
      expect.objectContaining({ email: 'test@example.com' })
    );
    expect(mockOnSubmit).toHaveBeenCalledTimes(1);
  });
  
  it('disables submit button when form has errors', () => {
    // ARRANGE
    const { getByRole } = render(<QuoteForm />);
    
    // ACT
    const submitButton = getByRole('button', { name: /submit/i });
    
    // ASSERT
    expect(submitButton).toBeDisabled();
  });
});
```

### Convenciones de Nomenclatura

- **Describe**: nombre del componente/hook
- **It/Test**: `{verbo} {qué hace} {condición}`
  - ✅ `renders submit button when form is valid`
  - ✅ `displays error message on network failure`
  - ❌ `test renders`, ❌ `QuoteFormTest`, ❌ `test1`

## Estructura de Archivos Obligatoria

```
backend/tests/
  UnitTests/
    Domain/[Feature]/[Entity]Tests.cs
    Application/[Feature]/Commands/[Command]HandlerTests.cs
    Application/[Feature]/Queries/[Query]HandlerTests.cs
  IntegrationTests/
    [Feature]IntegrationTests.cs

frontend/src/__tests__/
  components/[ComponentName].test.jsx
  hooks/use[HookName].test.js
  services/[ServiceName].test.js
```

## Cobertura ≥ 80% — BLOQUEANTE (PR Auto-Rechazado)

**Reglas Críticas**:
- ✅ PR aprovado si: Cobertura ≥ 80% en TODAS las rutas
- ❌ PR rechazado si: Cobertura < 80% en CUALQUIER archivo nuevo o modificado
- ❌ PR rechazado si: Cobertura de Domain < 85%
- ❌ PR rechazado si: Cobertura de Command/Query Handlers < 85%
- ❌ PR rechazado si: Cobertura de Controllers < 80%

**Por Capa** (mínimos innegociables):
| Capa | Cobertura mínima | Justificación |
|------|------------------|---------------|
| Domain (entidades, agregados) | 85% | Lógica pura, alta criticidad |
| Application (handlers, queries) | 85% | High-risk workflows |
| Infrastructure (repos, configs) | 75% | Lower risk, repetitive |
| API (Controllers, endpoints) | 80% | Routing, validation |
| Frontend (Components, hooks) | 80% | UI logic |

**Medición en Pipeline**:

```bash
# Backend — xUnit + coverlet
dotnet tool install -g coverlet.console
dotnet test /p:CollectCoverage=true /p:CoverletOutputFormat=json /p:CoverletOutput=./coverage
cat coverage/coverage.json | jq '.CoverageData[] | select(.CoverageBranchesPercentage < 0.80)'  # Rechazar si < 80%

# Frontend — Vitest
npm run test:coverage
npx nyc report --reporter=json
# Si coverage < 80%, exit 1
```

**GitHub Actions Integration**:

```yaml
- name: Check Coverage ≥ 80%
  run: |
    dotnet test /p:CollectCoverage=true /p:CoverletOutputFormat=json
    COVERAGE=$(cat coverage.json | jq '.CoverageData | map(.CoverageBranchesPercentage) | min')
    if (( $(echo "$COVERAGE < 0.80" | bc -l) )); then
      echo "❌ Coverage $COVERAGE% < 80% — PR REJECTED"
      exit 1
    fi
    echo "✅ Coverage $COVERAGE% >= 80% — PR APPROVED"
```

## Prohibiciones Absolutas

❌ Tests que dependen del orden de ejecución  
❌ Llamadas reales a Firebase, bases de datos o APIs  
❌ `Console.WriteLine` permanentes (usar Logging vía Moq)  
❌ Lógica condicional dentro de tests (if/else)  
❌ `Task.Delay` para sincronización (tests "flaky")  
❌ Tests que pasan ocasionalmente (non-deterministic)  
❌ Compartir estado entre tests (cada test 100% independiente)  
❌ Cobertura < 80% en PR nuevo (auto-rechazado)  

---

> Para quality gates, pirámide de testing, TDD y Gherkin, ver `[[docs/lineamientos/dev-guidelines.md]]` y `[[docs/lineamientos/qa-guidelines.md]]`.
