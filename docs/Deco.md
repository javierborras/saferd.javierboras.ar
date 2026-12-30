# Deco TMP y Terminals

Biblioteca C# para .NET 10 y servicio ASP.NET Core para cambiar el puerto WAN de una única regla RDP del Deco X50. El plugin de Terminals sigue siendo .NET Framework 4.8. La ejecución no requiere Python. El servicio y la rotación quedan desactivados hasta iniciarlos expresamente.

## Qué se verificó

El cliente .NET leyó tres reglas del X50 por TLS en el puerto 30001 con la huella SHA256 del certificado local. La huella en deco.pin procede del primer contacto en la LAN. Verificarla por un canal de confianza antes del despliegue. El servicio no acepta otro certificado del Deco. Tras renovar firmware o certificados, comprobar la identidad antes de cambiar el pin.

Se probaron los cuatro mensajes de C# con transporte simulado, la selección de puertos, el rechazo de reglas ambiguas, la suspensión ante errores y los permisos del panel HTTPS local con certificados de prueba. El CRUD real en C# también pasó en el X50. Se creó una regla TCP temporal 61053 → 61053, se cambió el puerto WAN a 61054 con el mismo ID y se eliminó. Dos lecturas finales confirmaron las tres reglas originales intactas. La prueba verificó la tabla NAT, sin abrir un servicio de escucha. Queda pendiente la reconexión ActiveX desde otra red. No se abrió un listener público.

## Compilar y probar

Desde la raíz, con el SDK de .NET 10 y Windows.

```powershell
dotnet build SafeRD.slnx -c Release
$env:DecoPinPath = "./local/deco.pin"
dotnet run -c Release --no-build --project tests/Deco.Check
dotnet run -c Release --no-build --project tests/Deco.Check -- --read
./tools/pack.ps1
```

Definir la variable de entorno Router para lecturas reales. El gateway real también requiere RdpLanIp. La prueba --temporary-crud exige además ExpectedRdpPort con el puerto WAN actual y realiza escrituras temporales. Los puertos de los ejemplos son ficticios.

El primer diagnóstico es local y usa el simulador. La opción --read pide las credenciales del propietario en la consola y consulta la tabla real. El pin no se incluye en el paquete. Mantener las credenciales en el servidor de la LAN y fuera del repositorio.

## Biblioteca

```csharp
using Deco.Tmp;
using var deco = new NatClient(host, sha256DelCertificado, email, password);
var tabla = await deco.ListAsync();
var rdp = tabla.Single(x => x.Name == "RDP" && x.InternalPort == "3389");
Console.WriteLine(rdp.ExternalPort);
```

| Método | TMP | Contrato |
|---|---|---|
| ListAsync | 0x40B0 | Devuelve las reglas con el nombre decodificado |
| AddAsync | 0x40B1 | Acepta NatRule.Create(nombre, protocolo, puertoExterno, ipInterna, puertoInterno) y devuelve el ID |
| UpdateAsync | 0x40B2 | Pasar la regla leída con el cambio deseado, por ejemplo `rdp with { ExternalPort = nuevoPuerto.ToString() }` |
| DeleteAsync | 0x40B3 | Recibe el identificador de la regla |

La biblioteca admite escritura de puertos individuales. Se conserva el protocolo tcp, udp o all de la regla. Tras una escritura sin respuesta, releer la tabla antes de hacer otro cambio. Las operaciones no se reenvían automáticamente. La implementación de TMP se basa en [deco-mcp](https://github.com/oscnord/deco-mcp/tree/f9f01fe0964598bded71ef6ccc5751cd6536bbc1), con aviso MIT en THIRD-PARTY.txt.

## Arquitectura y seguridad

El servicio debe ejecutarse dentro de la LAN. Terminals y el navegador acceden al servicio por HTTPS con certificado de cliente. El navegador de administración y Terminals usan certificados distintos identificados por la huella SHA256 completa. La CA del certificado del servidor debe ser de confianza para ambos equipos y el nombre DNS debe coincidir. No exponer el puerto 30001 ni enviar las credenciales TP-Link al cliente.

- GET /port?known=49001 mantiene la solicitud hasta 15 segundos y devuelve el número vigente en texto. Si cambia, responde en cuanto lo observa. Solo el lector y el administrador pueden consultar esta ruta.
- GET / y GET /status requieren el certificado administrador. El panel indica el último estado verificado, la hora y los errores.
- POST /rotate?expected=49001 exige certificado administrador, el origen exacto y la cabecera X-Deco-Action con valor rotate. El panel los envía tras confirmar. Se rechazan cambios sobre versiones obsoletas.
- Se verifica la regla por nombre, destino, protocolo, puerto LAN 3389 e ID durante la sesión. Para elegir el puerto externo se excluyen las reglas estáticas, incluidos rangos. No hay comprobación de reservas del ISP ni de colisiones con UPnP. El intervalo predeterminado es de 24 horas desde el arranque o el último cambio, con revisión cada 45 segundos. El rango por defecto es 49152 a 65535.
- Se modifica únicamente el puerto externo con 0x40B2. Se consulta la tabla antes y después de cada cambio. Si falla la validación se suspenden las escrituras hasta revisar y reiniciar el proceso. Una lectura posterior puede recuperar el puerto para el panel. La verificación del router no acredita acceso desde Internet.

## Preparación de certificados

En el equipo de Terminals ejecutar el primer comando. En el equipo o perfil independiente de recuperación ejecutar el segundo. Cada ejecución crea una clave local no exportable por un año y muestra la huella pública que necesita el servidor. Usar dos certificados distintos.

```powershell
.\tools\New-DecoClientCertificate.ps1 -Role Reader
.\tools\New-DecoClientCertificate.ps1 -Role Admin
```

El administrador debe poder entrar sin usar RDP. Si se pierde el dispositivo, sustituir la huella configurada y reiniciar el servicio. Para el servidor preparar un PFX con clave privada, nombre DNS y cadena de confianza. El script de inicio pide su contraseña y las credenciales Deco en la consola. Las entrega al proceso por variables de entorno temporales. Usar una cuenta restringida y no registrar su entorno.

## Prueba del servicio y activación

Ejemplo de valores que deben sustituirse. Usar un DNS de prueba que resuelva a la dirección de escucha. La configuración inicial escucha en loopback.

```powershell
$config = @{
    Origin = 'https://rd.ejemplo.net'
    ServerPfx = 'C:\Certificados\rd.pfx'
    ReaderSha256 = '<huella SHA256 lector>'
    AdminSha256 = '<huella SHA256 administrador>'
    BindAddress = '127.0.0.1'
    IntervalMinutes = 1440
}
.\tools\Start-Deco.ps1 @config -Simulation -EnableRotation
```

Detener con Ctrl+C entre pruebas. La simulación usa una tabla en memoria. No conectar un favorito de producción al simulador. Verificar primero el panel, los permisos y el acceso de recuperación. Para consultar el Deco real ejecutar el mismo comando sin ambos modificadores. Antes de publicar, confirmar que la regla WAN 443 termina en el servidor correcto, que ningún sitio usa esa dirección y que el firewall admite solo los orígenes previstos. No se incluyen cambios de IIS, firewall ni DNS.

Para la LAN cambiar BindAddress a la IP del servidor. El servicio permite ajustar Router, RdpLanIp, RuleName, Low y High por configuración de .NET. Activar la rotación real únicamente después de probar el acceso alternativo mediante `.\tools\Start-Deco.ps1 @config -EnableRotation`. Es un proceso de consola y no se instala automáticamente como servicio de Windows. La programación solo funciona mientras está en ejecución.

## Cliente Terminals

El cambio está en clients/terminals/Source/Terminals.Plugins.Rdp. Compilar el plugin y Terminals con MSBuild de Visual Studio. Usar el árbol de salida completo, incluido Plugins/Rdp. Configurar estas variables en el equipo remoto antes de abrir Terminals.

```powershell
$env:DECO_RDP_FAVORITE = 'Mi PC remota'
$env:DECO_RDP_ORIGIN = 'https://rd.ejemplo.net'
$env:DECO_RDP_READER_SHA256 = '<huella SHA256 lector>'
& '.\clients\terminals\Build\Output\Debug\Terminals.exe'
```

Solo se activa para el favorito con ese nombre. Usar un nombre único y el mismo host DNS en el favorito y en la API. El equipo RDP necesita NLA y un certificado RDP válido de confianza para ese nombre. Es independiente del certificado HTTPS. Si falta el API al iniciar, se cancela en lugar de enviar credenciales a un puerto antiguo. Mientras existe una conexión, se reintenta la lectura si cae la API. Un cambio confirmado desconecta y vuelve a conectar el control ActiveX. Puede pedir credenciales si no están disponibles en Terminals. El favorito almacenado no se modifica.

## Recuperación y límites

Si una rotación interrumpe la sesión, consultar el panel con el certificado administrador desde otro dispositivo. Si falla también HTTPS, usar la app Deco o el acceso local y comprobar la regla RDP. Detener el proceso antes de restaurar manualmente el puerto original si fuera necesario. Quitar DECO_RDP_FAVORITE y reiniciar Terminals para volver al puerto fijo del favorito. No asumir que detener el servicio restaura el puerto anterior.

El panel comparte la conectividad del sitio y no cubre una caída del servidor, la luz o Internet. Rotar puertos no sustituye una VPN ni RD Gateway con MFA. El proyecto heredado de Terminals restaura log4net 2.0.0 con avisos de seguridad de NuGet. Revisar y actualizar las dependencias antes de uso en producción.
