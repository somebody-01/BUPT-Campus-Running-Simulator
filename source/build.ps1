# 仅调用本机 Visual Studio 的 MSBuild 执行 Build，不还原依赖或启动目标程序。
[CmdletBinding()]
param(
    [string]$WindowsMetadata,
    [string]$MSBuildPath,
    [string]$BuildRoot = (Join-Path $PSScriptRoot 'build')
)

$ErrorActionPreference = 'Stop'
$pf86 = ${env:ProgramFiles(x86)}
if (-not $MSBuildPath) {
    $vswhere = Join-Path $pf86 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $MSBuildPath = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    }
    if (-not $MSBuildPath) {
        $MSBuildPath = (Get-Command MSBuild.exe -ErrorAction SilentlyContinue).Source
    }
}
if (-not $MSBuildPath -or -not (Test-Path -LiteralPath $MSBuildPath -PathType Leaf)) {
    throw '找不到 Visual Studio MSBuild，请通过 -MSBuildPath 指定本机已有的 MSBuild.exe。'
}
if (-not $WindowsMetadata) {
    $kits = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue).KitsRoot10
    if (-not $kits) { $kits = Join-Path $pf86 'Windows Kits\10' }
    $WindowsMetadata = Get-ChildItem -Path (Join-Path $kits 'UnionMetadata\10.*\Windows.winmd') -File -ErrorAction SilentlyContinue |
        Sort-Object -Property { [version]$_.Directory.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $WindowsMetadata -or -not (Test-Path -LiteralPath $WindowsMetadata -PathType Leaf)) {
    throw '找不到 Windows SDK 元数据，请通过 -WindowsMetadata 指定本机已有的 Windows.winmd。'
}
$release = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
if ($release -lt 528040) { throw '此工程需要 .NET Framework 4.8 或更高版本。' }

$project = Join-Path $PSScriptRoot '北邮校园跑模拟器.csproj'
$base = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BuildRoot)
$metadata = (Resolve-Path -LiteralPath $WindowsMetadata).Path
$parameters = @(
    $project, '/nologo', '/noautoresponse', '/t:Build', '/nr:false',
    '/p:Configuration=Release', '/p:UseSharedCompilation=false', '/verbosity:minimal',
    "/p:WindowsMetadata=$metadata", "/p:BaseIntermediateOutputPath=$base\obj/", "/p:OutputPath=$base\bin/"
)
& $MSBuildPath @parameters
if ($LASTEXITCODE -ne 0) { throw "MSBuild 编译失败，退出代码 $LASTEXITCODE。" }
