# Reparo: plan de trabajo

Sistema de órdenes de servicio para un taller de reparación de equipos (computadoras, celulares,
cámaras). Hecho con ASP.NET Core MVC sobre .NET 10 y publicado en IIS. Los datos de ejemplo son
ficticios.

## 1. Objetivo

Que un taller pueda recibir equipos, diagnosticarlos, cotizar, pedir la aprobación del cliente,
repararlos y entregarlos, con un historial de quién hizo qué. Que el cliente consulte el estado de
su equipo y apruebe o rechace la cotización sin crear una cuenta.

## 2. Alcance

**Entra**

| # | Función | Quién la usa |
|---|---------|--------------|
| F1 | Recepción: cliente, equipo, falla reportada, accesorios entregados | Personal |
| F2 | Ciclo de estados con historial (fecha, responsable, nota) | Personal |
| F3 | Cotización: líneas de repuestos y mano de obra, IVA 13 %, total | Personal |
| F4 | Consulta pública por código de orden + últimos 4 dígitos del teléfono | Cliente |
| F5 | Aprobar o rechazar la cotización desde la consulta pública | Cliente |
| F6 | Aprobación registrada por el personal (cuando el cliente llama) | Personal |
| F7 | Comprobante imprimible de recepción y de entrega | Personal |
| F8 | Panel con órdenes por estado y tiempo promedio de reparación (últimos 30 días) | Personal |
| F9 | Cuentas del personal con roles; alta de usuarios solo por un administrador | Admin |

**No entra (por ahora):** fotos de los equipos, notificaciones por correo o WhatsApp, facturación
electrónica, inventario de repuestos, varias sucursales, pagos en línea.

## 3. Decisiones técnicas

| Tema | Decisión | Por qué |
|------|----------|---------|
| Plataforma | .NET 10 (LTS) | Soporte hasta noviembre de 2028 |
| Web | ASP.NET Core **MVC** (controladores + vistas Razor) | Lo pide el encargo; separa rutas, lógica y presentación |
| Cuentas | ASP.NET Core Identity con roles `Admin` y `Tecnico` | Estándar del framework; sus pantallas vienen en Razor Pages y conviven con MVC |
| Datos | EF Core 10 + SQL Server (Express en el servidor, la misma instancia en desarrollo) | Lo usual junto a IIS; migraciones versionadas |
| Concurrencia | `rowversion` en la orden (control optimista) | Dos técnicos editando la misma orden no se pisan en silencio |
| Fechas | Se guardan en UTC; se muestran en hora de Costa Rica (UTC−6, sin horario de verano) | Evita errores al cambiar de servidor |
| Dinero | `decimal(18,2)` en colones; IVA = redondeo a 2 decimales, mitad hacia arriba, sobre el subtotal | Sin errores de coma flotante |
| Interfaz | Bootstrap 5 (viene en la plantilla) + validación jQuery discreta | Rápido, accesible, sin paso de compilación de front |
| Idioma | Interfaz en español; código en inglés | Convención habitual |
| Pruebas | xUnit: dominio (unitarias) e integración con `WebApplicationFactory` contra SQL Server real | Lo que falla en producción (consultas, concurrencia) se prueba con la base real |
| Servidor | IIS 10, hosting *in-process*, grupo de aplicaciones "No Managed Code" | El modelo recomendado para ASP.NET Core en IIS |

## 4. Modelo de dominio

```
Customer 1 ── * ServiceOrder 1 ── * StatusChange
                     │
                     └── 1 ── * QuoteLine
```

- **Customer**: nombre, teléfono, correo (opcional).
- **ServiceOrder**: código público, equipo (tipo, marca, modelo, serie), falla reportada,
  accesorios, diagnóstico, estado, decisión sobre la cotización (pendiente/aprobada/rechazada,
  quién y cuándo), técnico asignado, fechas de creación y entrega, `RowVersion`.
- **QuoteLine**: tipo (repuesto o mano de obra), descripción, cantidad, precio unitario.
- **StatusChange**: estado anterior, estado nuevo, fecha UTC, usuario, nota.

**Código público:** `R-` + número de orden con 5 dígitos (`R-00142`). Es adivinable a propósito
(se dicta por teléfono); por eso la consulta pide también los últimos 4 dígitos del teléfono y
tiene límite de intentos.

### Estados y transiciones

```
Recibido ─▶ Diagnóstico ─▶ Esperando aprobación ─┬─(aprobada)─▶ En reparación ─▶ Listo ─▶ Entregado
                                                 └─(rechazada)─────────────────▶ Listo
```

| Desde | Hacia | Condición |
|-------|-------|-----------|
| Recibido | Diagnóstico | — |
| Diagnóstico | Esperando aprobación | Hay diagnóstico y al menos una línea de cotización |
| Esperando aprobación | En reparación | La cotización está aprobada |
| Esperando aprobación | Listo | La cotización está rechazada (se devuelve sin reparar) |
| En reparación | Listo | — |
| Listo | Entregado | Se registra la fecha de entrega |

Toda transición fuera de la tabla se rechaza en el dominio, no solo en la interfaz. La cotización
solo se edita en Diagnóstico.

## 5. Rutas

| Ruta | Controlador / acción | Acceso |
|------|----------------------|--------|
| `/` | `HomeController.Index`: portada con el formulario de consulta | Público |
| `/consulta` (POST) | `TrackingController.Find` | Público, con límite de intentos |
| `/consulta/{codigo}` | `TrackingController.Details` (requiere la verificación anterior) | Público |
| `/consulta/{codigo}/decision` (POST) | `TrackingController.Decide` | Público |
| `/taller` | `Taller/DashboardController.Index` | Personal |
| `/taller/ordenes` | `Taller/OrdersController.Index` (filtros, búsqueda, paginación) | Personal |
| `/taller/ordenes/nueva` | `OrdersController.Create` | Personal |
| `/taller/ordenes/{id}` | `OrdersController.Details` (historial, cotización, acciones) | Personal |
| `/taller/ordenes/{id}/estado` (POST) | `OrdersController.ChangeStatus` | Personal |
| `/taller/ordenes/{id}/cotizacion` | `QuotesController.Edit` | Personal |
| `/taller/ordenes/{id}/comprobante` | `OrdersController.Receipt` (vista para imprimir) | Personal |
| `/taller/usuarios` | `Taller/UsersController` | Solo Admin |
| `/cuenta/...` | Identity (Razor Pages): entrar, salir, acceso denegado | — |

El área `Taller` lleva `[Authorize]` a nivel de área; `UsersController` exige el rol `Admin`.

## 6. Seguridad

- Sin registro público: las cuentas las crea un administrador. El primer administrador sale de la
  configuración (secretos de usuario en desarrollo, variables de entorno del grupo de aplicaciones
  en IIS). Ninguna contraseña en el repositorio.
- Antifalsificación en todos los POST (filtro global).
- Límite de intentos en la consulta pública (limitador de ASP.NET Core por IP), y la consulta no
  revela si el código existe cuando el teléfono no coincide.
- Cookies `HttpOnly`, `Secure` y `SameSite=Lax`; HTTPS obligatorio y HSTS fuera de desarrollo.
- Claves de Data Protection guardadas en disco en una carpeta propia: si no, cada reciclaje del
  grupo de aplicaciones invalida las sesiones.
- Bloqueo de cuenta tras 5 intentos fallidos.
- Encabezados: `X-Content-Type-Options`, `Referrer-Policy`, `Content-Security-Policy` básica.
- Datos de ejemplo solo en Desarrollo.

## 7. Pruebas

| Nivel | Qué cubre |
|-------|-----------|
| Unitarias (dominio) | Cada transición válida e inválida; totales e IVA con redondeo; formato del código; edición de la cotización bloqueada fuera de Diagnóstico |
| Integración (web + SQL Server) | Consulta pública: código correcto + teléfono incorrecto no revela nada; límite de intentos; aprobar desde la consulta; el área Taller redirige al login sin sesión; un Técnico no entra a Usuarios; conflicto de concurrencia devuelve un aviso, no un error 500 |

Las pruebas de integración crean una base con nombre único por ejecución y la borran al final.
La cadena de conexión viene de la variable `REPARO_TEST_DB` (por defecto, la instancia local).

**Integración continua:** GitHub Actions en Ubuntu con SQL Server como servicio: compilación con
advertencias como errores, `dotnet format --verify-no-changes`, pruebas.

## 8. Publicación en IIS

Dos scripts de PowerShell en `deploy/`, documentados con capturas en el README:

1. **`setup-iis.ps1`** (una vez, como administrador):
   - activa IIS y sus módulos; verifica el ASP.NET Core Hosting Bundle;
   - crea el grupo de aplicaciones `Reparo` ("No Managed Code", identidad `ApplicationPoolIdentity`, carga del perfil de usuario);
   - crea el sitio con enlace HTTPS (certificado autofirmado para la demo local);
   - crea las carpetas del sitio, de registros y de claves, con permisos solo para `IIS APPPOOL\Reparo`;
   - da acceso a la base a ese mismo usuario con autenticación de Windows (sin contraseña en la cadena);
   - pone las variables de entorno en el grupo de aplicaciones, no en `web.config`.
2. **`publish.ps1`** (cada versión):
   - `dotnet publish -c Release`;
   - aplica las migraciones con un *bundle* de EF Core;
   - pone `app_offline.htm`, copia los archivos y lo quita;
   - comprueba que `/health` responda 200.

## 9. Fases

| Fase | Entrega | Listo cuando |
|------|---------|--------------|
| 0. Base | SDK, SQL Server Express, solución (`Reparo.Web`, `Reparo.Tests`), CI, README | `dotnet build` y `dotnet test` pasan en local y en CI |
| 1. Dominio y datos | Entidades, máquina de estados, cálculo de la cotización, configuración de EF, primera migración | Pruebas unitarias del dominio en verde; la base se crea con la migración |
| 2. Área del taller | Identity en español, roles, órdenes (lista, alta, detalle, cambio de estado), cotización, concurrencia | Flujo completo de una orden hecho a mano; pruebas de integración de acceso y concurrencia |
| 3. Parte pública | Consulta, aprobación del cliente, límite de intentos, comprobantes | Pruebas de integración de la consulta en verde |
| 4. Panel y pulido | Panel, páginas de error, registros, accesibilidad (teclado, etiquetas, contraste) | Revisión con el navegador a 1280 px y 390 px |
| 5. IIS | `setup-iis.ps1`, `publish.ps1`, README con capturas | La app corre en IIS local con HTTPS y autenticación de Windows contra SQL Server |
| 6. Portafolio | Caso de estudio en avt.codes; demo pública opcional (Azure App Service en Windows, que corre sobre IIS) | Enlace en el portafolio y en el CV |

## 10. Riesgos

| Riesgo | Mitigación |
|--------|------------|
| Instalar SQL Server Express o el Hosting Bundle requiere permisos de administrador | Scripts claros; el administrador los ejecuta una vez |
| El plan gratuito de Azure puede no admitir dominio propio ni SQL Server gratis | La demo pública es opcional; lo principal es IIS local documentado |
| Las pantallas de Identity vienen en inglés | Se generan solo las que se usan (entrar, salir, acceso denegado, cambiar contraseña) y se traducen |
| Alcance que crece | Lo de "No entra" queda fuera hasta terminar la fase 6 |
