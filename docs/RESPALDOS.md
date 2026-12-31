# Respaldos y material de investigación

## Qué quedó

| Ubicación | Contenido y retención |
|---|---|
| local/originales.zip | Respaldo histórico de DecoNet y deco-poc, con capturas, informe completo y un script de diagnóstico. Conservar como copia canónica privada. Puede contener información sensible. |
| local/paquetes-historicos/ | Paquete original Deco.Tmp 0.1.0. Conservar como referencia histórica de publicación. |
| local/deco.pin | Huella local que usa el cliente. Conservar fuera de Git. |
| local/terminals-* | Caché restaurable con Restore-Terminals.ps1. |
| research/deco/ | Scripts históricos saneados, dependencias y referencias fijadas por revisión. Mantener en Git para entender las mediciones; las capturas se recuperan del ZIP privado. |

El ZIP contiene 2.149 entradas. Se verificó su CRC, se extrajo en un directorio temporal y se comparó cada archivo extraído con su entrada mediante SHA-256. El SHA-256 del ZIP es:

`a65cfcc61b5ba60c8343acc78df74df2ea44cbcbd616869f8dd420322660947f`

## Recuperación

1. Verificar el hash con `Get-FileHash -LiteralPath local/originales.zip -Algorithm SHA256`.
2. Crear un directorio temporal privado vacío y extraer allí con `Expand-Archive -LiteralPath local/originales.zip -DestinationPath $restoreDir`. Usar una ruta fuera del árbol versionado y asignarla antes a la variable.
3. Abrir `deco-poc/API-Deco-X50.md` o las capturas necesarias en esa ubicación. El respaldo también contiene las fuentes originales. Las versiones originales de los scripts pueden tener valores privados y algunos scripts escriben en el router.
4. Eliminar la extracción temporal cuando termine la consulta. No compartir el ZIP, las capturas, los secretos o los archivos restaurados en Git. Esta restauración comprueba archivos históricos. Las bases y la configuración del servidor necesitan sus propios respaldos.

## Qué se retiró

- La copia expandida de la investigación bajo local/deco-poc. Sus 22 archivos coincidían byte por byte con el ZIP.
- El árbol pre-consolidation. Port Watch y Detector IoT contenían salidas reproducibles. Las fuentes residuales de Terminals coincidían con la revisión upstream o con el árbol actual. Se conservó el paquete histórico de Deco y se verificó que el pin duplicado coincidía con la copia activa.
- Los elementos retirados se enviaron a la Papelera. Conservar el ZIP hasta contar con una copia privada equivalente y verificar su restauración.
