---
name: unit-testing
description: Genera tests unitarios e integración para backend y/o frontend. Lee la spec y el código implementado. Requiere spec APPROVED e implementación completa.
argument-hint: "<nombre-feature> [backend|frontend|ambos]"
---

# Unit Testing

## Definition of Done — verificar al completar

- [ ] Cobertura ≥ 80% en lógica de negocio (quality gate bloqueante)
- [ ] Tests aislados — sin conexión a DB real ni Firebase (siempre mocks)
- [ ] Escenario feliz + errores de negocio + validaciones de entrada cubiertos
- [ ] Los cambios no rompen contratos existentes del módulo

## Prerequisito — Lee en paralelo

```
[[specs/<feature>.spec.md]]        (criterios de aceptación)
código implementado en backend/ y/o frontend/
[[instructions/backend.instructions.md]]   (xUnit + Moq)
[[instructions/frontend.instructions.md]]  (Vitest + Testing Library)
```

## Output por scope

### Backend → `backend/tests/UnitTests/`

| Archivo | Cubre |
|---------|-------|
| `Presentation/Controllers/<Feature>ControllerTests.cs` | Endpoints: 200/201, 400, 401, 404, 422 |
| `Application/Services/<Feature>ServiceTests.cs` | Lógica: happy path + errores de negocio |
| `Infrastructure/Repositories/<Feature>RepositoryTests.cs` | Queries: parámetros y retornos correctos |

### Frontend → `frontend/src/__tests__/`

| Archivo | Cubre |
|---------|-------|
| `components/<Feature>.test.jsx` | Render + interacciones (click, submit) |
| `hooks/use<Feature>.test.js` | Estado inicial + respuesta API + error handling |
| `pages/<Feature>Page.test.jsx` | Render completo con providers |

## Patrones core

```csharp
// Backend — AAA con Moq (xUnit)
public class FeatureServiceTests
{
    [Fact]
    public async Task Create_WithValidData_ReturnsSuccess()
    {
        // Arrange — preparar datos y contexto
        var mockRepo = new Mock<IFeatureRepository>();
        mockRepo
            .Setup(r => r.FindByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((Feature?)null);
        mockRepo
            .Setup(r => r.CreateAsync(It.IsAny<Feature>()))
            .ReturnsAsync(new Feature { Uid = "abc", Name = "test" });
        var service = new FeatureService(mockRepo.Object);
        
        // Act — ejecutar la acción bajo prueba
        var result = await service.CreateAsync(new CreateFeatureRequest { Name = "test" });
        
        // Assert — verificar resultado esperado
        Assert.NotNull(result);
        Assert.Equal("abc", result.Uid);
        mockRepo.Verify(r => r.CreateAsync(It.IsAny<Feature>()), Times.Once);
    }
}
```

```js
// Frontend — mock service + renderHook (Vitest + Testing Library)
vi.mock('../../services/featureService');
getFeatures.mockResolvedValue([{ uid: '1' }]);
const { result } = renderHook(() => useFeature());
await waitFor(() => expect(result.current.data).toHaveLength(1));
```

## Restricciones

- Solo `backend/tests/UnitTests/` o `frontend/src/__tests__/`. No modificar código fuente.
- Nunca conectar a DB real ni Firebase — siempre mocks (Moq para .NET).
- Cobertura mínima ≥ 80% en lógica de negocio (verificar con OpenCover/coverlet).
