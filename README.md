# SafeRD

Servicio Windows .NET 10 para monitorear disponibilidad y puertos. El módulo opcional de NAT administra la regla RDP con TMP. El panel IoT escucha en 127.0.0.1:5055 y Port Watch en 127.0.0.1:5056. NAT, rotación, SMTP y bloqueo automático están desactivados en la configuración distribuida. Revisar el entorno antes de ejecutar.

## Desarrollo en Windows

Instalar SDK .NET 10, Python 3.10+, Git, PowerShell 7, Visual Studio 2022 con MSBuild y referencias Framework 4.8. Ejecutar desde la raíz.

~~~powershell
./ci.ps1
./tools/pack.ps1
./tools/build-installer.ps1
~~~

La primera compilación descarga Terminals en la revisión fijada y adapta los proyectos restaurados. Python interviene en la preparación y verificación. La aplicación funciona en .NET. Para usar Deco.Tmp como NuGet local conservar juntos los tres paquetes de artifacts/packages.

## Estructura

- src contiene Domain, Application, Infrastructure y Host. El adaptador TMP mantiene un proyecto propio para distribución.
- clients conserva Tray, Android y la extensión de Terminals. contracts contiene PortFeed.
- tests incluye las suites y el simulador Deco.Check. tools agrupa instalador, scripts y watchdog externo.
- research contiene referencias sin dependencia de ejecución. local queda fuera de Git.

Para Android usar JDK 17, SDK 35 y desde clients/DetectorIot.Android ejecutar .\gradlew.bat testDebugUnitTest assembleDebug. Conservar la clave de firma original al actualizar.

Consultar [decisiones](docs/ADR-005.md), [NAT](docs/Deco.md), [plan de seguridad](docs/PLAN.md) y [validación](docs/VALIDACION.md). Los documentos en docs/legacy describen los procesos anteriores. No usar sus comandos de instalación.
