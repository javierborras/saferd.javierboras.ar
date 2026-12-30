# SafeRD

Trabajar desde la raíz de este repo. Leer docs/HANDOFF.md y docs/PLAN.md. Para RDP consultar deco/README.md y research/deco/README.md.
Ejecutar ./build-rdp.ps1 para compilar y probar sin el router. Port Watch y Detector IoT tienen suites independientes indicadas en README.md.
Mantener el contrato compatible con .NET Framework 4 en shared/PortFeed.cs. No guardar credenciales, capturas, claves ni certificados en Git.
Distinguir pruebas simuladas de despliegue. Mantener HTTP, HTTPS y RDP intactos durante pruebas temporales. La rotación real corta potencialmente el acceso remoto.
