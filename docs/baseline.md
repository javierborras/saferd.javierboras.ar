# Línea base 33ca6f7

SDK 10.0.405. Deco.Check valida tres escenarios, Port Watch 13 pruebas y Detector IoT 26. Se añaden dos inventarios estáticos de rutas y validación HTTP de tipo de contenido. Ejecutar pwsh ./ci.ps1 desde un checkout Windows con VS 2022 y referencias net40.

Para regenerar el CSV ejecutar dotnet list SafeRD.slnx package --include-transitive --format json > local/packages.json y python tools/inventory.py local/packages.json. Los tamaños corresponden a paquetes comprimidos. Auditoría con dotnet list SafeRD.slnx package --include-transitive --vulnerable. Hallazgos iniciales SQLitePCLRaw.lib.e_sqlite3 2.1.10 (GHSA-2m69-gcr7-jv3q) y log4net 2.0.0 en Terminals (NU1904). Gradle 8.10.2, JDK 17, tarea :app:dependencies --configuration debugRuntimeClasspath.
