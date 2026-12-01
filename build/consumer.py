"""Run the packaged documentation example in clean .NET 10 and 11 processes."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from xml.sax.saxutils import escape

from package_checks import PACKAGE, ROOT, TFMS, require


def smoke(feed, version, sha):
    readme = (ROOT / "src" / PACKAGE / "README.md").read_text(encoding="utf-8")
    examples = re.findall(r"```csharp\n(.+?)\n```", readme, re.S)
    require(len(examples) == 1, "Cannot locate the package quick start")
    with tempfile.TemporaryDirectory(prefix="rdata-consumer-") as tmp:
        root = Path(tmp)
        env = dict(os.environ, NUGET_PACKAGES=str(root / "packages"), KEELMATRIX_NO_TELEMETRY="1",
                   DOTNET_CLI_TELEMETRY_OPTOUT="1")
        (root / "NuGet.config").write_text(f"""<configuration>
  <packageSources><clear/><add key="candidate" value="{escape(str(feed))}"/>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources>
  <packageSourceMapping>
    <packageSource key="candidate"><package pattern="{PACKAGE}"/></packageSource>
    <packageSource key="nuget.org"><package pattern="*"/></packageSource>
  </packageSourceMapping></configuration>""", encoding="utf-8")
        shutil.copyfile(ROOT / "global.json", root / "global.json")
        for host in ("net10.0", "net11.0"):
            for asset in TFMS:
                app = root / (host + "-" + asset)
                app.mkdir()
                # Compile the second application against .NET Standard so NuGet also resolves
                # the real netstandard dependency group. Select the modern runtime independently.
                force_standard = asset == "netstandard2.0"
                target = asset if force_standard else host
                (app / "Smoke.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>{target}</TargetFramework>
    <UseAppHost>false</UseAppHost><LangVersion>13</LangVersion><CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup><ItemGroup>
    <PackageReference Include="{PACKAGE}" Version="[{version}]"/>
  </ItemGroup></Project>""", encoding="utf-8")
                (app / "Program.cs").write_text("using System.Reflection;\nusing System.Runtime.Versioning;\n" + examples[0] +
                    '\nConsumerChecks.Run(args[0]);\nvar a = typeof(RDataReader).Assembly;\nConsole.WriteLine(a.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName);'
                    '\nConsole.WriteLine(a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion);',
                    encoding="utf-8")
                shutil.copyfile(ROOT / "build" / "ConsumerChecks.cs", app / "ConsumerChecks.cs")
                fixtures = ROOT / "tests" / "KeelMatrix.RData.Tests" / "Fixtures"
                shutil.copyfile(fixtures / "workspace-v3-plain.rda", app / "workspace.rda")
                shutil.copyfile(fixtures / "metadata.rda", app / "metadata.rda")
                shutil.copyfile(ROOT / "tests" / "KeelMatrix.RData.Tests" / "Fixtures" / "observations-v3-gzip.rds",
                                app / "observations.rds")
                subprocess.run(["dotnet", "restore", "--configfile", str(root / "NuGet.config"), "--no-http-cache"], cwd=app, env=env, check=True)
                subprocess.run(["dotnet", "build", "-c", "Release", "--no-restore"], cwd=app, env=env, check=True)
                runtime = app / "host.runtimeconfig.json"
                runtime.write_text(json.dumps({"runtimeOptions": {"tfm": host, "rollForward": "LatestPatch",
                    "framework": {"name": "Microsoft.NETCore.App", "version": host[3:] + ".0"}}}), encoding="utf-8")
                output = subprocess.check_output(["dotnet", "exec", "--runtimeconfig", str(runtime),
                                                  str(app / "bin" / "Release" / target / "Smoke.dll"), str(fixtures)],
                                                 cwd=app, env=env, text=True).splitlines()
                expected = ".NETStandard,Version=v2.0" if force_standard else ".NETCoreApp,Version=v8.0"
                require(output[:4] == ["3", "True", "False", expected] and len(output) == 5
                        and output[4] == version + "+" + sha, f"{host}/{asset}: unexpected output {output}")
                print(f"{host}/{asset}: {', '.join(output)}", flush=True)
