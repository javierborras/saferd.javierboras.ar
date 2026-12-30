# ADR-003 · No reiniciar el server ante un ataque

Fecha: 2026-12-29  
Estado: aceptado  
Contexto: Port Watch detecta listeners y conexiones sospechosas, y fallos de login RDP.

## Contexto

Ante una alerta, una reacción posible es reiniciar el Windows. El operador preguntó si eso corta la comunicación del atacante y si sirve.

Un reboot tira las sesiones unos minutos. Después IIS, RDP, Detector IoT y Port Watch vuelven, y el puerto publicado sigue abierto. Un falso positivo reiniciaría producción.

## Decisión

Port Watch **no reinicia** el server cuando detecta un ataque o una conexión sospechosa.

La contención automática es banear la IP pública en Windows Firewall, según [ADR-001](ADR-001-respuesta-ante-ataque.md). Cerrar el puerto expuesto queda para la fase de superficie, no para un reboot.

## Consecuencias

- Una alerta no tumba sitios, monitoreo ni sesiones propias.
- El atacante no se va por un reinicio: hay que bloquear la IP o cerrar el forward.
- El reboot queda fuera de la política automática.
