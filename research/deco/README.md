# Investigación del Deco X50

El código activo está en [deco](../../deco/README.md). Estos scripts históricos generan las mediciones HTTP y TMP. El informe completo con cuerpos de respuesta está en [la copia local](../../local/deco-poc/API-Deco-X50.md), excluida de Git por los datos de red. La campaña HTTP tuvo 35 éxitos sobre 119 consultas y TMP tuvo 72 sobre 78.

| Operación TMP | Método C# | Resultado histórico |
| --- | --- | --- |
| 0x40B0 | ListAsync | Tabla leída |
| 0x40B1 | AddAsync | Regla temporal creada |
| 0x40B2 | UpdateAsync | Puerto externo actualizado con el mismo ID |
| 0x40B3 | DeleteAsync | Tabla inicial recuperada en dos lecturas |

Para reproducir el análisis, trabajar en local/deco-poc con una copia de los scripts y las capturas originales. sources.txt indica carpeta, origen y revisión de cada referencia. Los informes usan .source y .pydeco, y el transporte TMP de Python usa .oscnord/src. requirements.txt cubre el cliente HTTP. Los scripts pueden contactar al router y prueba_nat.py escribe reglas. No forman parte de la compilación ni del test automático.
Los scripts de acceso usan las variables de entorno Router, RdpLanIp y ExpectedRdpPort según la operación. Usar valores locales y evitar subir archivos generados.
