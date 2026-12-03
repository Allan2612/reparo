# Reparo

Órdenes de servicio para un taller de reparación de equipos: recepción, diagnóstico, cotización
con aprobación del cliente, reparación, cobro y entrega, con el historial de quién hizo qué. El
cliente consulta el estado de su equipo y responde la cotización con el código de la orden y un PIN
impreso en su comprobante, sin crear una cuenta.

Hecho con **ASP.NET Core MVC** (.NET 10), **Razor Pages** para las cuentas, **EF Core** y
**SQL Server**, para publicarse en **IIS**. Los datos de ejemplo son ficticios.

*Service-order system for a repair shop, built with ASP.NET Core MVC on .NET 10, EF Core and SQL
Server, hosted on IIS. Includes a public lookup with PIN, optimistic concurrency, database
constraints, and reports that use every common kind of SQL query.*

> En desarrollo. El plan completo, con alcance, decisiones y fases, está en [docs/PLAN.md](docs/PLAN.md).

## Estado

- [x] Fase 0: solución, pruebas, integración continua
- [x] Fase 1: dominio (estados, cotización, código público) y base de datos
- [x] Fase 1b: modelo v2 (pagos, garantía, estados nuevos, PIN, restricciones en la base) y datos de ejemplo
- [x] Fase 2: cuentas y área del taller
- [x] Fase 3: consulta pública con PIN y comprobantes
- [x] Fase 4: reportes (todos los tipos de consulta SQL)
- [x] Fase 5: publicación en IIS
- [ ] Fase 6: demo pública y caso de estudio

## Consultas SQL

Cada tipo de consulta está en una pantalla que un taller usaría, tiene su prueba contra SQL Server
con datos conocidos y, en los reportes, un botón "Ver SQL" que muestra lo que se ejecutó. El SQL
escrito a mano va siempre parametrizado (cadenas interpoladas que EF Core convierte en parámetros).

| Tipo | Dónde | Archivo |
|------|-------|---------|
| `INNER JOIN`, paginación `OFFSET`/`FETCH` | Lista de órdenes | [OrderListQuery.cs](src/Reparo.Web/Areas/Taller/Queries/OrderListQuery.cs) |
| `LEFT JOIN` (`LeftJoin` de .NET 10) | Carga por técnico | [ReportQueries.cs](src/Reparo.Web/Areas/Taller/Queries/ReportQueries.cs) |
| `RIGHT JOIN` (`RightJoin` de .NET 10) | Panel y órdenes por estado | [ReportQueries.cs](src/Reparo.Web/Areas/Taller/Queries/ReportQueries.cs) |
| `GROUP BY` + `HAVING` | Fallas repetidas; rechazo de cotizaciones por tipo de equipo | [ReportQueries.cs](src/Reparo.Web/Areas/Taller/Queries/ReportQueries.cs) |
| Subconsulta en `WHERE` (`AVG`) | Mejores clientes | [ReportQueries.cs](src/Reparo.Web/Areas/Taller/Queries/ReportQueries.cs) |
| `EXISTS` / `NOT EXISTS` + subconsulta correlacionada | Aviso de garantía en la orden / órdenes estancadas, con la fecha de su último cambio | [OrdersController.cs](src/Reparo.Web/Areas/Taller/Controllers/OrdersController.cs), [ReportQueries.cs](src/Reparo.Web/Areas/Taller/Queries/ReportQueries.cs) |
| `UNION` / `UNION ALL` | Búsqueda de clientes / línea de tiempo del cliente | [CustomerQueries.cs](src/Reparo.Web/Areas/Taller/Queries/CustomerQueries.cs) |
| `ROW_NUMBER()`, `LAG()`, `PERCENTILE_CONT`, `SUM() OVER` | Último movimiento, cuellos de botella, tiempos de reparación, caja | [ReportQueries.cs](src/Reparo.Web/Areas/Taller/Queries/ReportQueries.cs) |
| CTE recursivo | Cadena de reingresos por garantía | [WarrantyChainQuery.cs](src/Reparo.Web/Areas/Taller/Queries/WarrantyChainQuery.cs) |
| CTE + `GENERATE_SERIES` | Caja de 30 días, con los días sin ingresos en 0 | [ReportQueries.cs](src/Reparo.Web/Areas/Taller/Queries/ReportQueries.cs) |
| Vista | `v_OrderBalances`: saldo de cada orden | [migración](src/Reparo.Web/Data/Migrations/20261202185617_BalancesViewAndPrivacyProcedure.cs) |
| Procedimiento almacenado con parámetro `OUTPUT` | Anonimizar clientes inactivos (Ley 8968) | [migración](src/Reparo.Web/Data/Migrations/20261202185617_BalancesViewAndPrivacyProcedure.cs), [ReportsController.cs](src/Reparo.Web/Areas/Taller/Controllers/ReportsController.cs) |
| `ExecuteUpdate` / `ExecuteDelete` | Liberar las órdenes de un técnico desactivado / borrar PIN vencidos | [UsersController.cs](src/Reparo.Web/Areas/Taller/Controllers/UsersController.cs), [ReportsController.cs](src/Reparo.Web/Areas/Taller/Controllers/ReportsController.cs) |
| Transacción explícita | Recepción: cliente, orden y PIN, todo o nada | [OrdersController.cs](src/Reparo.Web/Areas/Taller/Controllers/OrdersController.cs) |
| Restricciones `CHECK` y claves foráneas | Reglas que la base defiende aunque el código las salte | [ReparoDbContext.cs](src/Reparo.Web/Data/ReparoDbContext.cs) |

## Correr en local

Requisitos: SDK de .NET 10 y SQL Server 2022 o posterior (Express sirve) en `.\SQLEXPRESS`.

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

## Publicar en IIS

Dos scripts de PowerShell en [deploy/](deploy/), para ejecutar como administrador:

1. **`setup-iis.ps1`** (una vez):
   - activa IIS y después instala el ASP.NET Core Hosting Bundle, verificado con su hash SHA-512;
   - crea el grupo de aplicaciones "Reparo": sin código administrado, identidad propia, perfil cargado para las claves de Data Protection y un solo proceso;
   - crea las carpetas, legibles solo por esa identidad;
   - crea el sitio HTTPS con un certificado autofirmado;
   - crea el inicio de sesión de SQL Server con autenticación de Windows, sin contraseña.
2. **`publish.ps1`** (cada versión):
   - compila en una carpeta nueva y genera el paquete de migraciones;
   - respalda la base y aplica las migraciones con la cuenta del administrador;
   - le da a la app solo lectura, escritura y ejecución del procedimiento (nunca `db_owner`);
   - cambia el sitio a la versión nueva y comprueba `/health`; si falla, vuelve a la anterior;
   - conserva las últimas tres versiones.

```powershell
.\deploy\setup-iis.ps1
.\deploy\publish.ps1 -SeedDemo   # -SeedDemo llena una base vacía con los datos de ejemplo
```

El sitio queda en `https://localhost:8443`. La integración continua también genera, en Windows, el
paquete que se publica.

## Pruebas

```powershell
dotnet test
```

Unitarias del dominio y del "siguiente paso" de cada orden; de integración contra SQL Server
(restricciones, concurrencia, el límite de intentos del PIN con peticiones en paralelo, cada reporte con
datos conocidos y con entradas como `O'Brien'--`); y HTTP con `WebApplicationFactory` (acceso,
antifalsificación, concurrencia entre dos formularios, consulta pública y que cada pantalla abra con
órdenes en todos los estados). Las de integración crean
una base temporal a partir de las migraciones y la borran al terminar. Para usar otro servidor,
defina `REPARO_TEST_DB` con una cadena de conexión sin `Database`.

## Estructura

```
src/Reparo.Web/
  Domain/            reglas del negocio: orden y sus estados, cotización, pagos, PIN
  Data/              EF Core: contexto, migraciones, sembrador de datos de ejemplo
  Areas/Taller/      área del personal (MVC): controladores, consultas, vistas
  Controllers/       portada, consulta pública, páginas de error
  Pages/Cuenta/      entrar, salir, cambiar contraseña (Razor Pages)
  Infrastructure/    filtros, hora de Costa Rica, cabeceras de seguridad
tests/Reparo.Tests/
  Domain/            pruebas unitarias de las reglas
  Infrastructure/    pruebas contra SQL Server real
  Reports/           cada reporte con datos conocidos
  Web/               pruebas HTTP
docs/PLAN.md         plan de trabajo
```
