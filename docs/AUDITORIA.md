# Auditoría estática de SafeRD

Base 926f0aa. Revisión estática de arquitectura, API, persistencia, despliegue, watchdog y clientes. La validación en producción sigue aplazada según el [ADR-007](adr/ADR-007-validacion-presencial-etapa-6.md).

| Prioridad | Hallazgo | Corrección propuesta |
|---|---|---|
| Alta | [Estado SQLite](../src/SafeRD.Infrastructure/Availability/Persistence/SqliteStateRepository.cs). Discovery, Cascade, los informes y los ACK leen y vuelven a guardar un registro completo. Dos actualizaciones concurrentes pueden perder un ACK o revertir una transición. | Actualizar campos por operación dentro de una transacción o usar versiones con relectura. |
| Alta | [Autenticación del panel](../src/SafeRD.Host/Api/RemoteAccessAuthMiddleware.cs). El servidor confía en loopback cuando faltan determinados encabezados. La seguridad depende de que cualquier proxy mantenga esa distinción. El token por query también puede quedar en registros. | Autenticar explícitamente las conexiones del proxy y migrar los consumidores a Authorization. |
| Alta | [Rotación NAT](../src/SafeRD.Application/Nat/Rotation.cs). Una escritura ambigua suspende rotaciones en memoria. El reinicio pierde esa suspensión. | Persistir el bloqueo y reconciliar la regla antes de reanudar. |
| Alta | [Instalador](../tools/PortWatch.Setup/Program.cs). Detiene el servicio y copia sobre la instalación anterior. Un fallo de copia o arranque puede dejar una versión parcial. | Preparar la publicación por separado y automatizar la reversión al fallar la comprobación local. |
| Media | [Watchdog](../tools/DetectorIot.CloudWatchdog/Services/WatchdogStateStore.cs). Trata cualquier error de lectura como estado vacío. También muta la caché antes de guardar. | Distinguir cancelación, corrupción y errores de E/S. Actualizar caché tras confirmar el guardado. |
| Media | [Heartbeat](../src/SafeRD.Infrastructure/Availability/Notifications/CloudHeartbeatService.cs). Replica el token del host y la clave VAPID privada al watchdog. | Limitar credenciales por función y proteger el estado y los respaldos de ambos procesos. |
| Media | [Instalador](../tools/PortWatch.Setup/WindowsServiceInstaller.cs) y [firewall](../src/SafeRD.Infrastructure/Ports/Firewall/WindowsFirewallBanEnforcer.cs). Esperan al proceso antes de drenar sus salidas. El adaptador de firewall tampoco comprueba el resultado de la espera antes de leer ExitCode. | Drenar ambos flujos en paralelo y tratar el vencimiento explícitamente. |
| Media | [Terminals](../clients/terminals/Source/Terminals.Plugins.Rdp/DecoPortFeed.cs). Cambia TLS para todo el proceso. | Acotar la configuración al feed y verificar ActiveX en la prueba presencial. |
| Media | [Panel móvil](../src/SafeRD.Host/wwwroot/mobile.html). El token persiste en localStorage y el HTML dinámico depende de escapes manuales. | Usar sesiones acotadas, crear nodos con textContent y añadir CSP. |

## Seguimiento de los hallazgos altos

- SQLite compara el estado esperado dentro de una transacción de escritura. Si otro proceso guardó primero, la operación obsoleta falla y debe empezar con una lectura nueva.
- Las API de monitoreo requieren token por encabezado incluso en loopback. El instalador usa /healthz para comprobar disponibilidad sin exponer datos. El dashboard de escritorio pide el token y la bandeja lee SafeRD_ApiToken. Configurar Monitor__RemoteApiToken antes del despliegue y conservar en el proxy el Host de loopback que espera SafeRD. Los enlaces de emparejamiento con token en el fragmento siguen funcionando.
- Para rotar en el Deco real, configurar RotationJournalPath en una carpeta persistente y escribible, fuera de Git. Usar una ruta distinta por regla administrada. Si queda el marcador, comparar la tabla con la línea base y reconciliarla durante la ventana presencial antes de retirar manualmente el marcador con SafeRD detenido.
- Setup prepara una publicación separada, conserva los datos y la configuración local y restaura el directorio anterior si falla el arranque o la verificación. La operación de archivos se prueba en un directorio temporal. La validación con el gestor de servicios sigue en la etapa 6.

## Seguimiento de los hallazgos medios

- El watchdog separa estado ausente de JSON inválido o errores de E/S. Cada operación lee el estado persistido y las escrituras se publican mediante archivo temporal y reemplazo. Un fallo conserva la versión anterior.
- Heartbeat dejó de transferir el token del host. Configurar Watchdog__UserApiToken con un valor propio, distinto de Watchdog__SharedSecret, e ingresarlo en el panel cloud y en los ajustes Android. El enlace de alerta abre el panel para confirmar con ese token. El alta de Android incluye cuatro archivos Kotlin que estaban omitidos por el patrón de directorios de datos.
- La sincronización de VAPID sigue siendo necesaria para enviar a suscripciones existentes desde el watchdog cuando el host cae. El estado cloud se cifra con ASP.NET Core Data Protection y migra el JSON anterior en la siguiente escritura correcta. Antes de desplegar, verificar persistencia y ACL del directorio de claves del proveedor de alojamiento y respaldarlo por separado. Los respaldos antiguos pueden contener material en claro. Al migrar, reemplazar el token de casa previamente compartido y revisar retención de esas copias.
- Setup y el adaptador de firewall drenan ambos flujos y aplican un límite de tiempo. La prueba ejecuta comandos inocuos con salida abundante y vencimiento.
- Terminals usa TLS 1.2 en su propio HttpClient y limita el cuerpo de la respuesta. La negociación y reconexión desde ActiveX siguen pendientes para la etapa presencial.
- El panel móvil usa almacenamiento por pestaña con vencimiento de ocho horas y elimina el token persistido antiguo. Los datos se insertan como texto y el javascript se sirve bajo CSP, con estilos en línea permitidos para conservar el diseño.

Validación aislada de estos cambios: 48 pruebas .NET, simulación Deco/mTLS, smoke HTTP con CSP, 20 pruebas de Android con APK debug y carga de 30 tipos del plugin RDP bajo CLR 4. Persiste una advertencia de código heredado del plugin. No se instaló el servicio ni se conectó un cliente ActiveX a una sesión remota.

## Pendiente de limpieza

Inventariar originales.zip, local/pre-consolidation, capturas locales y research/deco. Identificar qué puede regenerarse, qué documentación conserva valor y qué capturas contienen datos sensibles. Verificar hash y restauración de los respaldos a conservar. Documentar rutas, retención y procedimiento de recuperación antes de retirar duplicados o archivar scripts sustituidos. Mantener los datos sensibles fuera de Git.

## Arquitectura, SOLID y Clean Code

- La separación en capas y los puertos de persistencia y notificaciones permiten sustituir adaptadores. Los listeners de NAT y monitoreo separan sus rutas. Extender las pruebas de referencias a toda la solución.
- Domain mezcla políticas con opciones de despliegue, DTO y puertos para casos de uso. Acercar cada contrato a su consumidor. NatRule retiene JSON de transporte para preservar campos desconocidos. Trasladar ese detalle al adaptador conservando la compatibilidad.
- Program.cs, NatListener y HostedCloudWatchdog reúnen composición, endpoints y coordinación. Separar configuración, autorización y ejecución por módulo. Usar errores tipados en lugar de interpretar mensajes.
- Priorizar regresiones aisladas de concurrencia, autorización, persistencia y actualización fallida. La auditoría NuGet previa aporta cobertura para la solución moderna. Android, binarios upstream y plugins externos requieren verificación aparte.
