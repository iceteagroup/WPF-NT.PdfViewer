#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# Type-checks the iOS demo (samples/PdfViewerDemo.iOS) on a machine without the iOS workload (Linux): a net10.0 library
# with the demo's code, referencing the iOS reference assembly (Microsoft.iOS.dll from the Microsoft.iOS.Ref package on
# nuget.org, downloaded once into artifacts/ios-ref), WPF NT's iOS backend from the WPF-NT package (backends/ios) and
# the desktop build of the demo (its App and MainWindow). No registrar, no AOT, no app bundle: the real build needs macOS.
#
#   tools/ios-compile-check.sh
#
# IOS_REF_PACKAGE and IOS_REF_VERSION choose the reference package (default: the newest Microsoft.iOS.Ref.net10.0_26.2).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
dotnet="${DOTNET:-dotnet}"
package="${IOS_REF_PACKAGE:-Microsoft.iOS.Ref.net10.0_26.2}"
version="${IOS_REF_VERSION:-}"
cache="$root/artifacts/ios-ref/$package"
if [ ! -f "$cache/Microsoft.iOS.dll" ]; then
  mkdir -p "$cache"
  id="$(echo "$package" | tr '[:upper:]' '[:lower:]')"
  if [ -z "$version" ]; then
    version="$(curl -fsSL "https://api.nuget.org/v3-flatcontainer/$id/index.json" | python3 -c 'import json, sys; print(json.load(sys.stdin)["versions"][-1])')"
  fi
  echo "downloading $package $version"
  curl -fsSL -o "$cache/package.nupkg" "https://api.nuget.org/v3-flatcontainer/$id/$version/$id.$version.nupkg"
  python3 -c 'import sys, zipfile; open(sys.argv[2], "wb").write(zipfile.ZipFile(sys.argv[1]).read("ref/net10.0/Microsoft.iOS.dll"))' \
    "$cache/package.nupkg" "$cache/Microsoft.iOS.dll"
  rm -f "$cache/package.nupkg"
fi

# The desktop demo: App, MainWindow and SampleFile, compiled by the markup compiler.
"$dotnet" build "$root/samples/PdfViewerDemo" -v:q -nologo
demo="$(find "$root/samples/PdfViewerDemo/bin/Debug" -name PdfViewerDemo.dll | head -1)"
bin="$(dirname "$demo")"

# The IceTeaGroup.WPF-NT package the demo was restored with (its folder in the demo's restore).
wpfnt="$(python3 -c 'import json, os, sys
assets = json.load(open(sys.argv[1]))
folder = next(iter(assets["packageFolders"]))
print(next(os.path.join(folder, v["path"]) for k, v in assets["libraries"].items() if k.lower().startswith("iceteagroup.wpf-nt/")))' "$root/samples/PdfViewerDemo/obj/project.assets.json")"
ios_backend="$wpfnt/backends/ios/WpfNt.Platform.iOS.dll"
if [ ! -f "$ios_backend" ]; then
  echo "ios-compile-check: $ios_backend is missing: the IceTeaGroup.WPF-NT package has no iOS backend" >&2
  exit 1
fi

work="$root/artifacts/ios-compile-check"
mkdir -p "$work"
refs=""
for dll in "$bin"/*.dll; do
  case "$(basename "$dll")" in
    WpfNt.Platform.Sdl.dll|WpfNt.Platform.X11.dll|WpfNt.Platform.Windows.dll) ;;
    *) refs="$refs<Reference Include=\"$dll\" />" ;;
  esac
done
# Outside the repository's build files: a plain library, no WPF-NT SDK (the references are the demo's output).
cat > "$work/Directory.Build.props" <<'X'
<Project />
X
cp "$work/Directory.Build.props" "$work/Directory.Build.targets"
cat > "$work/IosCompileCheck.csproj" <<PROJ
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Library</OutputType>
    <AssemblyName>PdfViewerDemo.iOS.Check</AssemblyName>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <NoWarn>\$(NoWarn);CA1416;CA1422</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$root/samples/PdfViewerDemo.iOS/*.cs" />
    <Reference Include="$cache/Microsoft.iOS.dll" />
    <Reference Include="$ios_backend" />
    $refs
  </ItemGroup>
  <!-- WPF NT's WindowsBase, not the facade of the same name in the .NET reference pack. -->
  <Target Name="RemoveWindowsBaseFacade" AfterTargets="ResolveTargetingPackAssets">
    <ItemGroup>
      <Reference Remove="@(Reference)" Condition="'%(Reference.FrameworkReferenceName)' == 'Microsoft.NETCore.App' and '%(Filename)' == 'WindowsBase'" />
    </ItemGroup>
  </Target>
</Project>
PROJ
"$dotnet" build "$work/IosCompileCheck.csproj" -v:q -nologo
echo "ios-compile-check: OK"
