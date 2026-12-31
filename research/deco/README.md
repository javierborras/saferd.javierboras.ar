# Investigación del Deco X50

El código activo está en [Deco TMP en C#](../../docs/Deco.md). Estos scripts históricos generan las mediciones HTTP y TMP. El informe completo con cuerpos de respuesta está en la entrada `deco-poc/API-Deco-X50.md` de `local/originales.zip`, excluida de Git por los datos de red. La campaña HTTP tuvo 35 éxitos sobre 119 consultas y TMP tuvo 72 sobre 78.

| Operación TMP | Método C# | Resultado histórico |
| --- | --- | --- |
| 0x40B0 | ListAsync | Tabla leída |
| 0x40B1 | AddAsync | Regla temporal creada |
| 0x40B2 | UpdateAsync | Puerto externo actualizado con el mismo ID |
| 0x40B3 | DeleteAsync | Tabla inicial recuperada en dos lecturas |

Para reproducir el análisis, restaurar el respaldo en una carpeta temporal según [el inventario de recuperación](../../docs/RESPALDOS.md). sources.txt indica carpeta, origen y revisión de cada referencia. Los informes usan .source y .pydeco, y el transporte TMP de Python usa .oscnord/src. requirements.txt cubre el cliente HTTP. Los scripts pueden contactar al router y prueba_nat.py escribe reglas. No forman parte de la compilación ni del test automático.
Los scripts de acceso usan las variables de entorno Router, RdpLanIp y ExpectedRdpPort según la operación. Usar valores locales y evitar subir archivos generados.
