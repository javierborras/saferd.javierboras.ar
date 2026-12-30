# Plan de consolidación de SafeRD

Plan original. Ver [validación](VALIDACION.md) para el estado actual. La rama de integración conserva los procesos actuales. La arquitectura siguiente se implementará por etapas reversibles. El [plan de seguridad](PLAN.md) y los ADR vigentes siguen aplicando hasta documentar sus reemplazos.

## Destino

Un servicio Windows ASP.NET Core en .NET 10 reúne observación de puertos, disponibilidad, alertas y gestión NAT. Un único punto de composición registra dependencias, valida opciones y programa trabajos. Dentro de cada capa hay carpetas por función. Los clientes, el instalador y la sonda externa conservan procesos propios por plataforma, privilegios y ubicación.

| Ruta objetivo | Responsabilidad | Dependencias permitidas |
| --- | --- | --- |
| src/SafeRD.Domain | Reglas NAT, decisiones de bloqueo y estados de disponibilidad | Biblioteca base |
| src/SafeRD.Application | Casos de uso y puertos pequeños para lectura, escritura, reloj y notificaciones | Domain |
| src/SafeRD.Infrastructure | Cliente TMP, SQLite, eventos de Windows y adaptadores HTTP | Application y Domain |
| src/SafeRD.Host | API, panel, autenticación, trabajos y composición | Application, Infrastructure solo para registrar adaptadores |
| contracts/ | Esquemas públicos y contrato mínimo compatible con Framework 4 | Sin referencias al servicio |
| clients/ | Extensiones de Terminals, Tray y Android | Contratos públicos |
| tools/ | Instalación, restauración y monitor externo | Contratos según necesidad |
| tests/ | Unitarias, integración, contratos y arquitectura | Proyectos bajo prueba |

Conservar la API local en loopback durante la migración. El listener remoto solo admite rutas explícitas de NAT con mTLS, roles de lector y administrador y protección CSRF. Ningún endpoint remoto invoca el firewall. Si la escritura de reglas Windows necesita privilegios adicionales, mantener esa operación detrás de un adaptador aislado de mínimo privilegio. No elevar todo el host web. Mantener desactivada la rotación por defecto.

## Orden de trabajo

1. **Fijar la línea base.** Crear SafeRD.slnx y un comando de CI para compilación desde un checkout vacío. Registrar versiones, licencias, tamaños y dependencias transitivas con dotnet list package --include-transitive, auditoría de vulnerabilidades y árbol Gradle. Añadir pruebas de contrato para las rutas locales actuales y GET /port. Conservar el resultado de los tres bloques de Deco.Check, 13 pruebas de Port Watch y 26 de Detector IoT como mínimo.
2. **Separar dominio y casos de uso.** Mover primero PortWatch.Domain y sus políticas. Extraer de DetectorIot.Service las decisiones de disponibilidad y de Deco.Tmp la política de rotación. Separar validación, selección del puerto y persistencia. Inyectar reloj y selector para pruebas deterministas. Usar interfaces por consumidor, por ejemplo lectura NAT separada de escritura. Probar simuladores y adaptadores contra el mismo contrato. Prohibir por pruebas las referencias desde dominio hacia red, SQL o ASP.NET.
3. **Consolidar infraestructura.** Migrar adaptadores de PortWatch.Infrastructure, DetectorIot.Service y Deco.Tmp. Mantener inicialmente los archivos SQLite separados, con migraciones por módulo y restauración ensayada. Preservar la validación del certificado y la suspensión ante escrituras ambiguas. Una sola exclusión mutua serializa rotaciones manuales y programadas. Mantener la fachada de la biblioteca TMP mientras haya consumidores.
4. **Unificar el host.** Reemplazar las llamadas HTTP internas entre servicios por casos de uso después de verificar equivalencia. Documentar en un ADR el reemplazo de ADR-004. Migrar primero lecturas, luego notificaciones y por último escrituras. Conservar los contratos existentes para clientes. Asegurar que un fallo del Deco no detenga el monitoreo. Detener cada programador anterior antes de habilitar su reemplazo para evitar operaciones dobles.
5. **Limpiar carpetas y dependencias.** Aplicar la matriz inferior, una familia por commit. Actualizar rutas en instalación, CI, documentación y scripts antes de eliminar la ubicación anterior. Eliminar paquetes solo tras comprobar uso directo, generación de código, carga dinámica, publicación y pruebas. Registrar excepciones con responsable y fecha de revisión.
6. **Validar y retirar.** Ensayar en una máquina aislada la instalación, actualización y vuelta atrás. Verificar panel, avisos, persistencia, mTLS, denegación de rutas y reconexión ActiveX con acceso alternativo. Las escrituras reales requieren una ventana de prueba acordada. Para revertir, parar el host nuevo, recuperar las copias de configuración y datos y reactivar los servicios previos. Comparar las reglas NAT antes de cualquier reparación.

## Matriz de limpieza

| Origen | Decisión y condición de salida |
| --- | --- |
| port-watch/src y tests | Reutilizar capas y pruebas. Mover Setup a tools y conservar ServiceController solo allí. Retirar Service tras migrar el instalador. |
| detector-iot/src y tests | Integrar Service y panel. Conservar Android y Tray en clients y CloudWatchdog fuera del servidor para detectar su caída. Probar heartbeat y Web Push. |
| deco/ | Separar TMP, Gateway y Check en infraestructura, host y pruebas. Mover scripts a tools. Mantener el aviso MIT y validar el paquete generado. |
| shared/ | Mover PortFeed a contracts y verificar compilación tanto en .NET 10 como en Framework 4. |
| terminals/ | Mantener licencia y archivos modificados. Restaurar fuentes externas por SHA en build. Inventariar plugins cargados dinámicamente antes de excluir VNC, ICA, VMRC u otros del artefacto RDP. |
| research/ | Conservar referencias y scripts reproducibles fuera de producción. Archivar los generadores históricos cuando exista una alternativa verificada. |
| docs/ y raíz | Unificar guía, ADR, solución y scripts. Retirar soluciones anteriores solo cuando CI compile todos los destinos. |
| local/, bin, obj, packages, artifacts, .gradle | Excluir de Git. Purgar únicamente salidas reproducibles. Conservar respaldos, credenciales y capturas bajo gestión local separada. |

## Paquetes y calidad

- Centralizar versiones modernas en Directory.Packages.props. Revisar por separado el salto de .NET 9 a 10. Compartir versión de Microsoft.Data.Sqlite y Hosting.WindowsServices. Tras la fusión dejar la integración Windows en Host y el proveedor SQL en Infrastructure.
- Logging.Abstractions y Options se repiten en los proyectos de Port Watch. Conservar referencias directas donde se consuman y eliminar las redundantes con prueba de compilación. Mantener Lib.Net.Http.WebPush en los dos ejecutables que envían avisos si ambos lo necesitan.
- Homologar Microsoft.NET.Test.Sdk, xunit y su runner. Limitar coverlet a pruebas. Revisar compatibilidad de System.IO.Hashing 11 con el destino y mantener BouncyCastle mientras el cliente TMP lo requiera.
- Bloquear publicación de Terminals hasta resolver el aviso crítico de log4net 2.0.0 y revisar System.Net.Http. Evaluar migración del cliente a Framework 4.8 antes de reemplazar EntityFramework 5, SharpZipLib, Newtonsoft.Json y FluentValidation. Probar apertura de favoritos, RDP y carga de plugins con cada cambio.
- Usar nombres del dominio, métodos con una responsabilidad y errores explícitos. Evitar clases de utilidades globales. Añadir pruebas de sustitución para implementaciones reales y simuladas. Exigir formato, revisión de secretos, compilación limpia de cada destino y pruebas de regresión en cada PR.
