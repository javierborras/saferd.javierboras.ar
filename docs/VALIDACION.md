# Integración de SafeRD

La solución moderna usa .NET 10 y versiones centralizadas. SQLite nativo se fija explícitamente para evitar la versión vulnerable transitiva. Windows se registra en Host y ServiceController se referencia directamente solo en Setup.

## Excepciones

El mantenedor de SafeRD revisará el 2027-01-31 los plugins externos, EntityFramework 5 y FluentValidation 6 del cliente heredado. El build genera Terminals y RDP. No redistribuir builds históricos ni otros plugins sin validarlos. Mantener generadores históricos fuera de producción.

Los cambios de servicio, firewall, NAT y la reconexión ActiveX exigen una máquina aislada y acceso alternativo. No ejecutar dos programadores sobre la misma regla. Setup usa LocalService y valida los puertos predeterminados. Conservar configuración local fuera de la publicación.
