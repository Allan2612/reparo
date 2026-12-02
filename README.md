# Reparo

Órdenes de servicio para un taller de reparación de equipos: recepción, diagnóstico, cotización
con aprobación del cliente, reparación y entrega, con el historial de quién hizo qué. El cliente
consulta el estado de su equipo con el código de la orden, sin crear una cuenta.

Hecho con **ASP.NET Core MVC** (.NET 10), **EF Core** y **SQL Server**, y publicado en **IIS**.
Los datos de ejemplo son ficticios.

> En desarrollo. El plan completo, con alcance, decisiones y fases, está en [docs/PLAN.md](docs/PLAN.md).

## Estado

- [x] Fase 0: solución, pruebas, integración continua
- [x] Fase 1: dominio (estados, cotización, código público) y base de datos
- [ ] Fase 2: área del taller (cuentas, órdenes, cotización)
- [ ] Fase 3: consulta pública y aprobación del cliente
- [ ] Fase 4: panel y pulido
- [ ] Fase 5: publicación en IIS
- [ ] Fase 6: caso de estudio

## Correr en local

Requisitos: SDK de .NET 10 y SQL Server (Express sirve) en `.\SQLEXPRESS`.

```powershell
dotnet tool restore
dotnet ef database update -p src/Reparo.Web
dotnet run --project src/Reparo.Web
```

## Pruebas

```powershell
dotnet test
```

Las pruebas de integración crean una base temporal en SQL Server a partir de las migraciones y la
borran al terminar. Para usar otro servidor, defina `REPARO_TEST_DB` con una cadena de conexión
sin `Database`.

## Estructura

```
src/Reparo.Web/
  Domain/       reglas del negocio: orden, estados, cotización, cliente
  Data/         EF Core: contexto y migraciones
  Controllers/  MVC
  Views/        Razor
tests/Reparo.Tests/
  Domain/          pruebas unitarias de las reglas
  Infrastructure/  pruebas contra SQL Server real
docs/PLAN.md       plan de trabajo
```
