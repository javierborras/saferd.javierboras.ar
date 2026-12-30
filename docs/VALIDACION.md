# Integración de SafeRD

La solución moderna usa .NET 10 y versiones centralizadas. SQLite nativo se fija explícitamente para evitar la versión vulnerable transitiva. Windows se registra en Host y ServiceController se referencia directamente solo en Setup.

## Excepciones

El mantenedor de SafeRD revisará el 2027-01-31 los plugins externos, EntityFramework 5 y FluentValidation 6 del cliente heredado. El build genera Terminals y RDP. No redistribuir builds históricos ni otros plugins sin validarlos. Mantener generadores históricos fuera de producción.

Los cambios de servicio, firewall, NAT y la reconexión ActiveX exigen una máquina aislada y acceso alternativo. No ejecutar dos programadores sobre la misma regla. Setup usa LocalService y valida los puertos predeterminados. Conservar configuración local fuera de la publicación.

## Evidencia de la rama

- CI en clon limpio de la etapa 5 y CI final en el árbol de trabajo. Resultado final de 44 pruebas .NET, tres bloques simulados de Deco.Check y 20 pruebas Android con APK debug.
- NuGet sin avisos de vulnerabilidad directos o transitivos en los 11 proyectos de SafeRD.slnx. MSBuild de Terminals sin NU19xx en el grafo compilado. Persisten dos advertencias de código heredado CS0168 y CS0109 en compilación limpia. Esta auditoría no cubre el ecosistema completo de Android ni plugins externos.
- Prueba de entrega con claves efímeras y transporte capturado en memoria para heartbeat y Web Push. El destino de heartbeat requiere HTTPS y no se siguen redirecciones.
- Panel, estado, VAPID, puertos, rechazo de rutas cruzadas, solicitudes reenviadas y mTLS probados en loopback. El ensayo detectó que el listener de puertos anterior aceptaba encabezados de proxy. La versión nueva devuelve 403. No exponer ninguna versión de ese puerto mediante túneles.
- tools/check-plugin.ps1 cargó los 30 tipos del plugin RDP en CLR 4. El directorio Plugins/Rdp contiene el plugin y dos ensamblados de interoperabilidad MSTSC.
- Dos publicaciones win-x64 ejecutadas en carpetas temporales con trabajos apagados. Se instaló la primera por copia, se inició la segunda con los mismos datos y se recuperó la primera con una copia previa. Se conservó la clave pública VAPID. Repetir con python tools/smoke.py NUEVO/SafeRD.Host.dll ANTERIOR/SafeRD.Host.dll para versiones compatibles con --offline=true.

## Condiciones pendientes de despliegue

**Pruebas aplazadas hasta que el propietario esté frente al PC y confirme la ventana.** Seguir el [ADR-007](adr/ADR-007-validacion-presencial-etapa-6.md) antes de continuar.

1. En una VM Windows con consola alternativa instalar la primera publicación con Setup. Verificar cuenta LocalService, ACL de data, inicio tras reinicio y ausencia de programadores duplicados.
2. Detener y respaldar binarios, configuración y ambas bases. Actualizar con Setup, comprobar panel, avisos reales, carga de favoritos y reconexión ActiveX desde otra red en ventana acordada.
3. Detener SafeRD y restaurar el conjunto anterior completo. Si se vuelve a los servicios independientes, desactivar SafeRD antes de reactivarlos. Comparar tablas NAT sin escribir y comprobar acceso alternativo antes del retiro definitivo.

El entorno de desarrollo denegó el acceso a Hyper-V. No se registró el servicio, no se retiraron servicios en producción ni se modificaron reglas reales.
