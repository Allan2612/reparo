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
- [x] Fase 1b: modelo v2 (pagos, garantía, estados nuevos, PIN, restricciones en la base) y datos de ejemplo
- [ ] Fase 2: cuentas y área del taller
- [ ] Fase 3: consulta pública con PIN y comprobantes
- [ ] Fase 4: reportes (todos los tipos de consulta SQL)
- [ ] Fase 5: publicación en IIS
- [ ] Fase 6: demo pública y caso de estudio

## Correr en local

Requisitos: SDK de .NET 10 y SQL Server (Express sirve) en `.\SQLEXPRESS`.

```powershell
dotnet tool restore
dotnet ef database update -p src/Reparo.Web
dotnet run --project src/Reparo.Web
```

Para llenar una base vacía con datos de ejemplo (unas 200 órdenes ficticias en 6 meses, personal y
pagos), defina una contraseña de al menos 12 caracteres para las cuentas de ejemplo y arranque una vez
con el sembrador activado:

```powershell
dotnet user-secrets set "Seed:DemoPassword" "<contraseña>" -p src/Reparo.Web
dotnet run --project src/Reparo.Web -- --Seed:Demo=true
```

Las cuentas son `admin` (administradora) y `diego`, `maria`, `jose` (técnicos). El registro muestra
el código y el PIN de cinco órdenes abiertas para probar la consulta pública.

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
