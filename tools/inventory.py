"""Generate portable NuGet inventory from dotnet list package --format json."""
from pathlib import Path
import json, sys, xml.etree.ElementTree as ET
cache = Path.home()/'.nuget/packages'
rows = set()
for project in json.load(open(sys.argv[1],encoding='utf-8-sig'))['projects']:
    for framework in project['frameworks']:
        for kind in ['topLevelPackages','transitivePackages']:
            for item in framework.get(kind,[]):
                name,version = item['id'],item['resolvedVersion']
                path = cache/name.lower()/version
                spec = next(path.glob('*.nuspec'),None)
                license = ET.parse(spec).findtext('.//{*}license') if spec else None
                size = sum(p.stat().st_size for p in path.glob('*.nupkg'))
                rows.add((Path(project['path']).stem,kind,name,version,license or 'revisar',str(size)))
print('project,type,package,version,license,nupkg_bytes')
for row in sorted(rows):
    print(','.join(row))
