"""Apply a repeatable net48 overlay only to restored upstream build inputs."""
from pathlib import Path
import re

source = Path(__file__).resolve().parents[1]/'clients/terminals/Source'
dependencies = {
    'Terminals.Common': [('log4net','3.7.0','net462')],
    'Terminals': [
        ('Newtonsoft.Json','13.0.4','net45'),
        ('SharpZipLib','1.4.2','netstandard2.0'),
        ('System.Memory','4.5.5','net461'),
        ('System.Buffers','4.5.1','net461'),
        ('System.Numerics.Vectors','4.5.0','net46'),
        ('System.Runtime.CompilerServices.Unsafe','4.5.3','net461'),
        ('System.Threading.Tasks.Extensions','4.5.4','net461')
    ]
}
for name, packages in dependencies.items():
    project = source/name/(name+'.csproj')
    config = source/name/'packages.config'
    xml = project.read_text(encoding='utf-8-sig')
    manifest = config.read_text(encoding='utf-8-sig')
    if '<SafeRDOverlay>1</SafeRDOverlay>' in xml:
        continue
    xml = xml.replace('<TargetFrameworkVersion>v4.0</TargetFrameworkVersion>',
                      '<TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\n'
                      '    <SafeRDOverlay>1</SafeRDOverlay>\n'
                      '    <AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>')
    for package,version,tfm in packages:
        assembly = 'ICSharpCode.SharpZipLib' if package == 'SharpZipLib' else package
        manifest = re.sub(fr'<package id="{re.escape(package)}"[^>]+/>','',manifest)
        manifest = manifest.replace('</packages>',f'<package id="{package}" version="{version}" targetFramework="net48" />\n</packages>')
        xml = re.sub(fr'<Reference Include="{re.escape(assembly)}[,"].*?</Reference>','',xml,flags=re.S)
        hint = fr'..\packages\{package}.{version}\lib\{tfm}\{assembly}.dll'
        xml = xml.rstrip().removesuffix('</Project>') + (f'<ItemGroup><Reference Include="{assembly}"><HintPath>{hint}</HintPath></Reference></ItemGroup></Project>')
    config.write_text(manifest, encoding='utf-8')
    project.write_text(xml, encoding='utf-8-sig')
