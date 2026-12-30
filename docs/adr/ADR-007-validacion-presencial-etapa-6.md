# ADR-007 · Aplazar la validación presencial de la etapa 6

**Decisión aceptada. Pruebas pendientes y sin fecha programada.**

## Contexto

El propietario accede por RDP desde fuera de casa. Si el Deco deja de responder o se pierde la regla de acceso, la misma conexión que permite administrar el equipo puede quedar inutilizada. El panel HTTPS y una VPN que atraviese ese router también pueden perder conectividad.

La [evidencia disponible](../VALIDACION.md) incluye simulaciones y una reversión en directorios temporales. Falta verificar el servicio Windows y la reconexión real desde otra red.

## Decisión

Aplazar las pruebas pendientes hasta que el propietario confirme que está físicamente frente al PC, que puede administrar el Deco localmente y que autoriza iniciar la ventana. No programar una ejecución automática. Un commit, un push o una compilación no autorizan el despliegue.

Hasta entonces, para esta etapa no conectar al Deco, cambiar NAT o firewall, instalar o reiniciar servicios, reiniciar equipos ni activar la rotación. Mantener el acceso vigente.

## Secuencia para la ventana presencial

1. **Preparación.** Verificar acceso por consola local y disponer de otro dispositivo con datos móviles. Guardar fuera de Git la tabla NAT inicial, la configuración, los binarios y ambas bases. Comprobar que se pueden recuperar. Identificar y evitar programadores duplicados.
2. **Entorno aislado.** En una VM Windows con Deco simulado, instalar, actualizar y revertir SafeRD. Verificar permisos de LocalService, inicio tras reinicio, panel, avisos, persistencia y rechazo de rutas no autorizadas. Si falla, detener la prueba.
3. **Deco real con regla temporal.** Leer y comparar la tabla inicial. Usar una regla temporal identificable y puertos libres. Verificar alta, edición y baja por ID. Confirmar con dos lecturas que la tabla volvió al estado inicial y que HTTP, HTTPS y RDP permanecieron intactas.
4. **RDP productivo.** Solo con autorización expresa para este paso, verificar una conexión externa inicial y realizar un único cambio manual supervisado. Comprobar el puerto anunciado por mTLS, la reconexión de Terminals desde otra red, el tiempo de recuperación y la continuidad de la sesión. No dejar rotación periódica activa al terminar.

## Interrupción y recuperación

Ante pérdida de acceso, timeout del Deco, respuesta ambigua o diferencias inesperadas, detener el programador y suspender escrituras. No reintentar a ciegas. Desde la consola local, recuperar primero la administración del router. Leer la tabla antes de reparar y restaurar únicamente los cambios confirmados de la prueba. Si falla el servicio, detener SafeRD y recuperar la versión, configuración y bases anteriores antes de reactivar procesos previos.

## Cierre

Verificar la tabla original, el acceso externo y la ausencia de tareas duplicadas. Registrar resultados y fallos sin credenciales, certificados ni datos de red sensibles en [VALIDACION.md](../VALIDACION.md). Si queda algún paso sin verificar, mantener la etapa abierta. La activación permanente requiere una decisión posterior.
