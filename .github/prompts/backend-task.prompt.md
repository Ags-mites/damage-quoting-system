---
name: backend-task
description: Implementa una funcionalidad en backend .NET 8+ basada en una spec ASDD aprobada.
argument-hint: "<nombre-feature> (debe existir .github/specs/<nombre-feature>.spec.md)"
agent: Backend Developer
tools:
  - edit/createFile
  - edit/editFiles
  - read/readFile
  - search/listDirectory
  - search
  - execute/runInTerminal
---

Implementa el backend para el feature especificado, siguiendo la spec aprobada.

**Feature**: ${input:featureName:nombre del feature en kebab-case}

## Pasos obligatorios:

1. **Lee la spec** en `.github/specs/${input:featureName:nombre-feature}.spec.md` — si no existe, detente e informa al usuario.
2. **Revisa el código existente** en `backend/` para entender patrones actuales y naming conventions.
3. **Implementa en orden**:
  - `backend/*.Domain/` — entidades, value objects y reglas de dominio
  - `backend/*.Application/` — casos de uso, handlers, DTOs y validaciones
  - `backend/*.Infrastructure/` — `DbContext`, repositories y `IEntityTypeConfiguration`
  - `backend/*.API/` — controllers ASP.NET Core, middleware y DI
4. **Registra dependencias** en `Program.cs` del proyecto `.API`.
5. **Verifica compilación** ejecutando: `cd backend && dotnet build`

## Restricciones:
- Seguir Clean Architecture de 4 proyectos: `.Domain`, `.Application`, `.Infrastructure`, `.API`.
- Usar EF Core Code-First para persistencia; no scripts SQL/manuales fuera de migraciones.
- Todo código C# debe usar **File-scoped namespaces** y **Primary Constructors**.
- Todas las operaciones de DB deben ser `async`/`await`.
