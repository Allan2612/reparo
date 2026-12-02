# Reparo: plan de trabajo (v2)

Sistema de órdenes de servicio para un taller de reparación de equipos (computadoras, celulares,
cámaras). Hecho con ASP.NET Core MVC sobre .NET 10, EF Core y SQL Server, y publicado en IIS. Los
datos de ejemplo son ficticios.

La v2 incorpora tres revisiones independientes del plan (arquitectura, seguridad y datos, producto);
la sección 12 resume qué cambió y por qué.

## 1. Objetivo

Que un taller pueda recibir equipos, diagnosticarlos, cotizar, pedir la aprobación del cliente,
repararlos, cobrar y entregarlos, con un historial de quién hizo qué. Que el cliente consulte el
estado de su equipo y responda la cotización sin crear una cuenta.

El proyecto además muestra, en pantallas que un taller usaría de verdad, todos los tipos de consulta
SQL habituales (sección 6).

## 2. Alcance

**Entra**

| # | Función | Quién la usa |
|---|---------|--------------|
| F1 | Recepción: buscar o crear el cliente por teléfono, equipo, falla, accesorios, cargo de diagnóstico | Personal |
| F2 | Ciclo de estados con historial (fecha, responsable, nota) | Personal |
| F3 | Cotización: repuestos y mano de obra, IVA 13 %, total | Personal |
| F4 | Pagos: adelanto, cargo de diagnóstico, pago final; efectivo, tarjeta o SINPE | Personal |
| F5 | Garantía: días de garantía al entregar; reingreso por garantía enlazado a la orden original | Personal |
| F6 | Búsqueda única por código, nombre, teléfono o serie; ficha del cliente con su historial | Personal |
| F7 | Consulta pública con código de orden + PIN impreso en el comprobante | Cliente |
| F8 | Aprobar o rechazar la cotización desde la consulta pública o por teléfono (queda registrado el canal) | Cliente / Personal |
| F9 | Comprobantes imprimibles de recepción y de entrega, con las condiciones del taller | Personal |
| F10 | Reportes (sección 6) | Personal |
| F11 | Cuentas del personal con roles; altas y bajas solo por un administrador | Admin |

**No entra:** fotos de los equipos, notificaciones automáticas (se ofrece un enlace de WhatsApp con
el código), facturación electrónica, inventario de repuestos, varias sucursales, pagos en línea,
recotizar durante la reparación.

## 3. Decisiones técnicas

| Tema | Decisión | Por qué |
|------|----------|---------|
| Plataforma | .NET 10 (LTS, soporte hasta noviembre de 2028) | .NET 11 ya salió, pero es STS, recién lanzado y con el mismo fin de soporte; LTS es lo habitual en empresas |
| Web | ASP.NET Core **MVC**: controladores, vistas Razor, modelos de vista | Lo pide el encargo |
| Cuentas | ASP.NET Core Identity (`AddIdentity` con roles) y **pantallas propias en Razor Pages** (`Pages/Cuenta`: entrar, salir, acceso denegado, cambiar contraseña) | Sin el paquete de interfaz por defecto no existen páginas de registro ni de recuperación; las pantallas quedan en español y son código propio |
| Datos | EF Core 10 + SQL Server 2025 Express | Lo usual junto a IIS |
| Consultas | LINQ para el día a día (incluye `LeftJoin`/`RightJoin` de .NET 10); SQL parametrizado (`SqlQuery`/`FromSql` interpolados) para ventanas, CTE y `UNION`; vista y procedimiento creados en migraciones | Usar SQL directo donde LINQ no llega, sin abrir la puerta a inyección |
| Concurrencia | `rowversion` en la orden; toda operación sobre la orden (incluidas cotización y pagos) actualiza `UpdatedAtUtc`, y el `RowVersion` viaja en un campo oculto de cada formulario | Si no, dos personas en dos pantallas nunca chocan, y agregar una línea de cotización no toca la fila de la orden |
| Integridad | Restricciones `CHECK` y claves foráneas en la base, además de las reglas del dominio | Las actualizaciones masivas y el SQL directo no pasan por el dominio |
| Estados | Tabla `OrderStatuses` (código, nombre, orden) sembrada desde el código | Clave foránea que valida el estado, orden correcto en los reportes y un `RIGHT JOIN` natural |
| Personas | Responsables como claves foráneas a los usuarios; el historial guarda además el nombre de ese momento | Permite los `JOIN` de los reportes; los usuarios se desactivan, no se borran |
| Fechas | UTC en la base (con un convertidor que marca `DateTimeKind.Utc` al leer); se muestran en hora de Costa Rica (UTC−6 fijo, sin horario de verano) | Evita desfases de 6 horas al cambiar de servidor |
| Dinero | `decimal(18,2)` en colones; IVA redondeado a 2 decimales, mitad hacia arriba, sobre el subtotal; la tasa se guarda en la orden | Si el IVA cambia, las cotizaciones aprobadas no cambian |
| Cultura | `es-CR` para mostrar; los montos se ingresan con `type="number"` y se leen con cultura invariante (enlazador propio para `decimal`) | En es-CR el separador decimal es la coma; sin esto el formulario de cotización falla |
| Interfaz | Bootstrap 5.3 y validación discreta de jQuery (jQuery 3.7, que es la versión que esa librería admite) | Sin paso de compilación de front |
| Pruebas | xUnit v3 con Microsoft.Testing.Platform; unitarias del dominio; integración con `WebApplicationFactory` contra SQL Server real; `FakeTimeProvider` para el tiempo | Lo que falla en producción se prueba con la base real |
| Paquetes | Gestión central de versiones (`Directory.Packages.props`), versiones fijas, `.editorconfig`, advertencias como errores | Compilaciones repetibles |
| Servidor | IIS 10, hosting *in-process*, grupo de aplicaciones "No Managed Code" con un solo proceso | El limitador de intentos vive en memoria |
| Registros | Proveedor del Visor de eventos de Windows para advertencias y errores; el stdout del módulo solo para diagnosticar | Viene incluido en Windows; sin datos personales en los registros |

## 4. Modelo de datos

```
OrderStatuses 1 ─┐
                 * 
Customers 1 ── * ServiceOrders 1 ── * QuoteLines
                    │  │  │    └─ 1 ── * StatusChanges ── * ─ 1 AspNetUsers
                    │  │  └─ 1 ── * Payments ─────────── * ─ 1 AspNetUsers
                    │  └─ 1 ── 0..1 TrackingAccess
                    └─ ParentOrderId (reingreso por garantía) ── 0..1 ServiceOrders
                 AssignedToId ── 0..1 AspNetUsers
```

- **Customers**: nombre, teléfono (solo dígitos, índice), correo opcional.
- **ServiceOrders**: equipo (tipo, marca, modelo, serie, como tipo complejo), falla, accesorios,
  diagnóstico, estado, cargo de diagnóstico, tasa de IVA, decisión de la cotización (pendiente,
  aprobada, rechazada) con canal (web o teléfono), quién la registró y cuándo, técnico asignado,
  días de garantía, orden original si es reingreso, `CreatedAtUtc`, `UpdatedAtUtc`,
  `DeliveredAtUtc`, `RowVersion`.
- **QuoteLines**: tipo (repuesto o mano de obra), descripción, cantidad (1 a 999), precio unitario (≥ 0).
- **Payments**: tipo (adelanto, diagnóstico, final), medio (efectivo, tarjeta, SINPE), monto (> 0),
  fecha, quién lo recibió.
- **StatusChanges**: de, a, fecha, usuario (clave foránea y nombre de ese momento), nota. No se borra
  en cascada.
- **TrackingAccess**: hash del PIN, intentos fallidos y bloqueo hasta. Va en una tabla aparte para
  que los intentos públicos no cambien el `RowVersion` de la orden.

**Código público:** `R-` + número de orden con 5 dígitos (`R-00142`). Es adivinable a propósito
(se dicta por teléfono); el secreto es el PIN.

**Monto a cobrar:** el total de la cotización si se aprobó; el cargo de diagnóstico si se rechazó o
se canceló después del diagnóstico. Un reingreso por garantía no cobra diagnóstico.

### Estados y transiciones

```
Recibido ─▶ En diagnóstico ─▶ Esperando aprobación ─┬─(aprobada)─▶ En reparación ⇄ Esperando repuestos
   │              │                    │            │                   │
   └──────────────┴────────────────────┴─▶ Cancelada └─(rechazada)─┐    ▼
                                                                   └─▶ Listo para retirar ─▶ Entregado
                                                                          │
                                                                          └─(90 días)─▶ Abandonado
```

| Desde | Hacia | Condición |
|-------|-------|-----------|
| Recibido | En diagnóstico | — |
| En diagnóstico | Esperando aprobación | Hay diagnóstico y al menos una línea de cotización |
| Esperando aprobación | En reparación | Cotización aprobada |
| Esperando aprobación | Listo para retirar | Cotización rechazada (se devuelve sin reparar) |
| En reparación | Esperando repuestos | Nota obligatoria (qué repuesto) |
| Esperando repuestos | En reparación | — |
| En reparación | Listo para retirar | — |
| Recibido, En diagnóstico, Esperando aprobación | Cancelada | Nota obligatoria |
| Listo para retirar | Entregado | Saldo pagado; se fijan la fecha de entrega y los días de garantía |
| Listo para retirar | Abandonado | Más de 90 días en Listo; solo Admin |

Toda transición fuera de la tabla se rechaza en el dominio. Los estados **nunca** se cambian con una
actualización masiva: siempre por el dominio, para que quede el historial.

### Restricciones en la base

- `Quantity BETWEEN 1 AND 999`, `UnitPrice >= 0`, `Amount > 0`, `DiagnosisFee >= 0`.
- `DeliveredAtUtc` no es nula si y solo si el estado es Entregado.
- La decisión es distinta de Pendiente si y solo si `QuoteDecidedAtUtc` no es nula.
- Estado como clave foránea a `OrderStatuses`.
- Índices: `ServiceOrders(Status, CreatedAtUtc)`, `ServiceOrders(SerialNumber)`,
  `StatusChanges(ServiceOrderId, AtUtc)`, `Customers(Phone)`.

## 5. Estructura MVC

- **Modelos de vista** por pantalla; nunca se enlazan entidades.
- **Filtros globales:** `AutoValidateAntiforgeryToken`; uno que convierte `DomainException` en un
  error del formulario y `DbUpdateConcurrencyException` en un aviso ("otra persona cambió esta
  orden; recargue").
- **Post/Redirect/Get** con mensajes en `TempData`.
- **Vistas parciales:** tabla de la cotización (detalle, consulta pública y comprobante), paginador.
- **View components:** contadores del panel, "mis órdenes" en el menú.
- **Tag helper:** `<status-badge status="...">`.
- **Rutas por atributo** en español con restricciones (`{id:int}`), área `Taller`.
- **Autorización:** política por defecto que exige sesión; `[AllowAnonymous]` en la portada, la
  consulta pública y `/health`; el área `Taller` exige rol `Admin` o `Tecnico`; usuarios y
  abandonos solo `Admin`.
- **Páginas de estado** en español (`UseStatusCodePagesWithReExecute`) para 403 y 404.

### Rutas

| Ruta | Acción | Acceso |
|------|--------|--------|
| `/` | Portada con el formulario de consulta | Público |
| `/consulta` (POST) | Verifica código + PIN y muestra el estado (sin datos en la URL) | Público, con límites |
| `/consulta/decision` (POST) | Aprobar o rechazar; reenvía código + PIN ocultos y los vuelve a verificar | Público, con límites |
| `/taller` | Panel | Personal |
| `/taller/ordenes` | Lista con filtros, búsqueda y paginación | Personal |
| `/taller/ordenes/nueva` | Recepción | Personal |
| `/taller/ordenes/{id:int}` | Detalle: historial, cotización, pagos, acciones | Personal |
| `/taller/ordenes/{id:int}/estado` (POST) | Cambio de estado | Personal |
| `/taller/ordenes/{id:int}/cotizacion` | Editor de la cotización | Personal |
| `/taller/ordenes/{id:int}/pagos` (POST) | Registrar un pago | Personal |
| `/taller/ordenes/{id:int}/comprobante` | Comprobante imprimible | Personal |
| `/taller/clientes/{id:int}` | Ficha del cliente | Personal |
| `/taller/reportes/...` | Reportes (sección 6) | Personal |
| `/taller/usuarios` | Altas, bajas y roles | Admin |
| `/cuenta/entrar`, `/cuenta/salir`, `/cuenta/acceso-denegado`, `/cuenta/contrasena` | Razor Pages | — |
| `/health` | Estado de la app y la base, sin detalles | Público |

## 6. Consultas SQL: dónde aparece cada tipo

Cada fila tiene su pantalla, su prueba de integración sobre datos de ejemplo conocidos y su archivo.
En los reportes, un botón "Ver SQL" muestra la consulta que se ejecutó.

| Tipo | Pantalla | Qué responde | Cómo |
|------|----------|--------------|------|
| `INNER JOIN` | Lista de órdenes | Órdenes con cliente y técnico | LINQ |
| `LEFT JOIN` | Carga por técnico | Órdenes abiertas por técnico, incluidos los que tienen 0 | LINQ `LeftJoin` (.NET 10) |
| `RIGHT JOIN` | Panel | Órdenes por estado, incluidos los estados vacíos | LINQ `RightJoin` con `OrderStatuses` |
| `GROUP BY` + `HAVING` | Fallas repetidas | Marca y modelo con 3 o más órdenes en 90 días | LINQ |
| `GROUP BY` + `HAVING` | Rechazo por tipo de equipo | Porcentaje de cotizaciones rechazadas (mínimo 5) | LINQ |
| Subconsulta correlacionada | Lista de órdenes | Días en el estado actual | LINQ |
| Subconsulta en `WHERE` | Mejores clientes | Clientes que gastan más que el promedio | LINQ |
| `EXISTS` | Recepción | Aviso de garantía: la misma serie se entregó hace menos de 90 días | LINQ `Any` |
| `NOT EXISTS` | Órdenes estancadas | Sin cambios de estado en 7 días | LINQ `!Any` |
| `UNION ALL` | Ficha del cliente | Línea de tiempo con estados y pagos | SQL parametrizado |
| `UNION` | Búsqueda | Coincidencias por código, teléfono o serie, sin repetidos | SQL parametrizado |
| `LAG()` | Cuellos de botella | Tiempo promedio en cada estado | SQL parametrizado |
| `PERCENTILE_CONT` | Tiempos de reparación | Mediana de días de recepción a entrega | SQL parametrizado |
| `SUM() OVER` | Caja | Ingresos por día con acumulado del mes | SQL parametrizado |
| `ROW_NUMBER()` | Panel | Último cambio de cada orden | SQL parametrizado |
| CTE recursivo | Detalle de la orden | Cadena de reingresos por garantía | SQL parametrizado |
| CTE + `GENERATE_SERIES` | Caja | Calendario de 30 días con los días sin ingresos en 0 | SQL parametrizado |
| Paginación `OFFSET`/`FETCH` | Lista de órdenes | Orden estable `CreatedAtUtc DESC, Id DESC` | LINQ `Skip`/`Take` |
| Vista | Saldos | `v_OrderBalances`: monto a cobrar, pagado y saldo por orden | Migración + entidad sin clave |
| Procedimiento almacenado | Privacidad | Anonimizar clientes sin órdenes en N años (Ley 8968) | Migración + `ExecuteSql` |
| `ExecuteUpdate` | Usuarios | Reasignar las órdenes abiertas de un técnico desactivado | EF |
| `ExecuteDelete` | Mantenimiento | Borrar bloqueos de consulta vencidos | EF |
| Transacción explícita | Recepción | Cliente + orden + acceso con PIN, todo o nada | `BeginTransaction` |

Reglas: solo SQL interpolado de EF (parametrizado); nunca concatenar texto; el orden por columna pasa
por un `switch` fijo; la advertencia EF1002 no se silencia; cada consulta se prueba con una entrada
como `O'Brien'--`.

## 7. Seguridad

- **Cuentas:** sin registro público; el primer administrador se crea solo si no existe ninguno, con
  datos de la configuración (secretos de usuario en desarrollo); nunca se reinicia su contraseña al
  arrancar. Contraseñas de 12 caracteres o más, sin reglas de mezcla. Bloqueo tras 5 intentos.
  Desactivar un usuario o cambiar su rol renueva su sello de seguridad; el sello se revalida cada
  minuto.
- **Consulta pública:**
  - código + PIN de 6 caracteres impreso en el comprobante, guardado como hash;
  - mismo mensaje y misma consulta para "no existe" y "PIN incorrecto";
  - límite por IP y además por orden (5 fallos al día bloquean la consulta web de esa orden);
  - se muestra lo mínimo: nombre de pila, equipo, estado, cotización; nunca teléfono ni serie;
  - la consulta se cierra 30 días después de la entrega;
  - el personal puede generar un PIN nuevo (reimprime el comprobante).
- **Formularios:** antifalsificación global; nada sensible en la URL.
- **Cabeceras:** HSTS fuera de desarrollo, `X-Content-Type-Options`, `Referrer-Policy`,
  `Content-Security-Policy` con `frame-ancestors 'none'`, `form-action 'self'`, `object-src 'none'`,
  `base-uri 'self'`; sin `X-Powered-By` ni cabecera `Server`.
- **Base de datos:** la identidad del grupo de aplicaciones solo tiene `db_datareader` y
  `db_datawriter` (más `EXECUTE` en el procedimiento); las migraciones las corre un administrador.
- **Datos personales (Ley 8968):** retención definida y anonimización por procedimiento; ningún
  teléfono ni PIN en los registros; página de privacidad.

## 8. Pruebas

| Nivel | Qué cubre |
|-------|-----------|
| Unitarias | Cada transición válida e inválida; monto a cobrar y saldo; IVA; garantía; código y PIN |
| Integración (base) | Restricciones `CHECK`; concurrencia al editar la cotización; cada consulta de la sección 6 con datos conocidos; entrada con comillas en cada consulta SQL |
| Integración (HTTP) | Sin sesión redirige a entrar; un usuario sin rol no entra al taller; un Técnico no entra a Usuarios; no existe `/Identity/Account/Register`; consulta pública con PIN malo no revela nada y bloquea tras 5 fallos; la decisión vuelve a verificar el PIN; dos ediciones de la misma orden por HTTP dan aviso y no error 500 |

Las pruebas de integración crean una base con nombre único y la borran al terminar.

**Integración continua:** Ubuntu con SQL Server en contenedor (formato, compilación, pruebas) y un
trabajo en Windows que genera el paquete de publicación para IIS.

## 9. Datos de ejemplo

Un sembrador determinista (semilla fija) activado con `Seed:Demo=true`, no ligado al entorno:
unas 200 órdenes en 6 meses, 3 técnicos, todos los estados, reingresos por garantía, rechazos,
pagos. Sirve para las capturas, la demo y las pruebas de los reportes.

## 10. Publicación en IIS

**`deploy/setup-iis.ps1`** (una vez, como administrador):
1. Activa IIS y sus módulos. **Después** instala o verifica el ASP.NET Core Hosting Bundle (si se
   instala antes, el módulo no queda registrado) y reinicia WAS/W3SVC.
2. Crea el grupo de aplicaciones `Reparo`: "No Managed Code", `ApplicationPoolIdentity`, cargar
   perfil de usuario, un solo proceso.
3. Crea el sitio con enlace HTTPS (certificado autofirmado para la demo local) y las carpetas de
   versiones, con permisos de lectura para `IIS APPPOOL\Reparo`.
4. Crea el inicio de sesión de SQL Server para `IIS APPPOOL\Reparo` con autenticación de Windows y
   le da solo lectura, escritura y ejecución del procedimiento.

**`deploy/publish.ps1`** (cada versión):
1. `dotnet publish -c Release -r win-x64` y genera el paquete de migraciones de EF.
2. Respaldo de la base (`BACKUP DATABASE`) y aplica las migraciones con la cuenta de administrador.
3. Copia a una carpeta nueva de versión, cambia la ruta física del sitio y recicla el grupo
   (la versión anterior queda para volver atrás).
4. Comprueba que `/health` responda 200.

**En el repositorio:** `web.config` con `hostingModel="inprocess"`, stdout apagado, sin
`X-Powered-By`; `appsettings.Production.json` con la cadena de conexión (no tiene contraseña) y
`AllowedHosts`. Las claves de Data Protection quedan en el perfil del grupo de aplicaciones,
protegidas con DPAPI; el criterio de terminado incluye comprobar que la sesión sobrevive a un
reciclaje.

## 11. Fases

| Fase | Entrega | Listo cuando |
|------|---------|--------------|
| 0. Base ✔ | Solución, pruebas, CI, README | Compila y pasa en local y en CI |
| 1. Dominio v1 ✔ | Estados, cotización, código, primera migración | Pruebas del dominio en verde |
| 1b. Modelo v2 | Cambios de la sección 4: estados nuevos, pagos, garantía, responsables con clave foránea, `UpdatedAtUtc`, restricciones, tabla de estados, PIN, convertidor UTC; migración inicial regenerada; sembrador | Pruebas de dominio y de base (restricciones, concurrencia de la cotización) en verde; la base de ejemplo se llena con un comando |
| 2. Cuentas y taller | Identity con pantallas propias, roles, filtros y convenciones MVC, lista y búsqueda, recepción, detalle, estados, cotización, pagos, ficha del cliente | Pruebas HTTP de acceso y de concurrencia en verde; flujo completo hecho a mano |
| 3. Parte pública | Consulta con PIN, decisión, límites, comprobantes | Pruebas HTTP de la consulta en verde |
| 4. Reportes | Todas las filas de la sección 6 con "Ver SQL"; panel | Cada consulta con su prueba sobre los datos de ejemplo |
| 5. IIS | Scripts, `web.config`, `/health`, registros, mínimo privilegio, trabajo de Windows en CI | Corre en IIS local con HTTPS y autenticación de Windows; la sesión sobrevive a un reciclaje; el error no muestra detalles; la cuenta de la app no es `db_owner` |
| 6. Demo y portafolio | Demo pública con usuarios de prueba, README con capturas y tabla de consultas, caso en avt.codes | Enlaces en el portafolio y en el CV |

Trabajo en commits pequeños, uno por cambio con sentido.

## 12. Qué cambió desde la v1

| Cambio | Origen |
|--------|--------|
| PIN impreso en vez de los 4 últimos dígitos del teléfono; límite por orden además de por IP; datos mínimos; nada en la URL | Seguridad |
| Pantallas de Identity propias en Razor Pages, sin el paquete de interfaz (que publica registro y recuperación) | Seguridad y arquitectura |
| `UpdatedAtUtc` en toda operación y `RowVersion` en los formularios: la concurrencia v1 no cubría la cotización ni dos pantallas | Seguridad y arquitectura (era un bug) |
| Restricciones en la base, historial sin borrado en cascada, tabla de estados, nombres de tabla en plural | Seguridad y arquitectura |
| Responsables como claves foráneas a los usuarios | Arquitectura y producto |
| Pagos, estados Esperando repuestos, Cancelada y Abandonado, garantía con reingreso, búsqueda y ficha del cliente | Producto |
| Sección de consultas SQL con pantalla, prueba y archivo para cada tipo | Pedido nuevo, con propuestas de las tres revisiones |
| Cultura es-CR con montos en cultura invariante; convertidor UTC; tasa de IVA guardada | Arquitectura y seguridad |
| IIS: orden de instalación, mínimo privilegio en SQL, respaldo antes de migrar, versiones para volver atrás, `web.config` en el repo, `/health`, Visor de eventos | Arquitectura y seguridad |
| Datos de ejemplo con un interruptor, no por entorno; demo pública obligatoria | Arquitectura y producto |
| Paquetes con versión central, `.editorconfig`, trabajo de Windows en CI | Arquitectura |

**Descartado:** recotizar durante la reparación (complica la máquina de estados sin mostrar nada
nuevo); actualización masiva de estados (salta el historial; los abandonos se marcan uno por uno
desde una lista que arma la consulta `NOT EXISTS`).
