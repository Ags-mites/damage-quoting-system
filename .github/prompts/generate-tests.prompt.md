---
name: generate-tests
description: Genera pruebas unitarias para backend (xUnit + Moq) y/o frontend (Vitest) en paralelo, basadas en la spec ASDD y el código implementado.
argument-hint: "<nombre-feature> [--backend] [--frontend] (por defecto genera ambos en paralelo)"
agent: Orchestrator
tools:
  - edit/createFile
  - edit/editFiles
  - read/readFile
  - search/listDirectory
  - search
  - execute/runInTerminal
---

Genera pruebas unitarias completas para el feature especificado.

**Feature**: ${input:featureName:nombre del feature en kebab-case}
**Scope**: ${input:scope:backend, frontend, o ambos en paralelo (default)}

## Pasos obligatorios:

1. **Lee la spec** en `.github/specs/${input:featureName:nombre-feature}.spec.md` — sección "Plan de Pruebas Unitarias".
2. **Si scope es "ambos"**: lanza en paralelo `Test Engineer Backend` + `Test Engineer Frontend`.
3. **Si scope es "backend"**: delega a `Test Engineer Backend`:
   - `backend/tests/UnitTests/Presentation/Controllers/${input:featureName:Feature}ControllerTests.cs`
   - `backend/tests/UnitTests/Application/Services/${input:featureName:Feature}ServiceTests.cs`
   - `backend/tests/UnitTests/Infrastructure/Repositories/${input:featureName:Feature}RepositoryTests.cs`
4. **Si scope es "frontend"**: delega a `Test Engineer Frontend`:
   - `frontend/src/__tests__/components/[Feature].test.jsx`
   - `frontend/src/__tests__/hooks/use[Feature].test.js`
   - `frontend/src/__tests__/pages/[Feature]Page.test.jsx`
5. **Verifica** que los tests corren:
   - Backend: `cd backend && dotnet test tests/UnitTests/`
   - Frontend: `cd frontend && npx vitest run`

## Cobertura obligatoria por test:
- ✅ Happy path (flujo exitoso)
- ❌ Error path (excepciones, errores de red, datos inválidos)
- 🔲 Edge cases (campos vacíos, duplicados, permisos)

## Restricciones:
- Cada test debe ser independiente (no compartir estado).
- Mockear SIEMPRE las dependencias externas (DB, Firebase, API).
- Para backend: usar `xUnit` + `Moq` (patrón AAA).
- Para frontend: usar `vitest` + `@testing-library/react`.
