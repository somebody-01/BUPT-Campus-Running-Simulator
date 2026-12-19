<#
.SYNOPSIS
检测 Windows 设备门户，或从匹配的 Windows 功能按需组件源完成离线安装。
.DESCRIPTION
Inspect 只读。Configure 在需要写入时须由管理员运行。SourcePath 接受文件夹、UNC 共享、已挂载的介质和 ISO。
脚本向标准输出写入单行 UTF-8 JSON。0 就绪，10 需要组件源，11 需要管理员，12 需要重启，
13 需要打开 Windows 设置，14 已取消，1 操作失败。安装使用 DISM /LimitAccess /NoRestart。
.EXAMPLE
.\PortalSetup.ps1
只读检测本机的组件、门户服务和 HTTPS 端口。
.EXAMPLE
.\PortalSetup.ps1 -Mode Configure -SourcePath 'D:\LanguagesAndOptionalFeatures'
在管理员 Windows PowerShell 中使用离线源。新安装完成后返回 12，请保存工作、手动重启电脑，再在 Windows 开发者设置中开启设备门户并重新检测。
#>
param([string]$Mode='Inspect', [string]$SourcePath='')

$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
[Console]::OutputEncoding=New-Object System.Text.UTF8Encoding($false)
# Prefer Windows' own modules even when launched elevated from another program.
$env:PSModulePath=(Join-Path $PSHOME 'Modules')+';'+(Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\Modules')
$capability='Tools.DeveloperMode.Core~~~~0.0.1.0'
$cbs='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing'
$webKey='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WebManagement\Service'
$osKey='HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$markerParent='SOFTWARE\BinhaiRun\DevicePortalSetup'
$restartSteps='请保存工作，手动重启电脑。重启后打开 Windows 开发者设置，开启「设备门户」，再回到本程序点「重新检测」。'
$notes=New-Object 'System.Collections.Generic.List[string]'
$result=[ordered]@{Status='Error';Code=1;Stage='检测系统';Message='';Details='';CapabilityName=$capability;
    CapabilityState='Unknown';CapabilityEvidence='';Build='';Architecture='';DeveloperMode=$false;
    ServiceState='Missing';StartType='';PortalAddress='';PortReachable=$false;RestartRequired=$false;Source='';NativeCode=''}
$mountedHere=$null
$root64=if([Environment]::Is64BitOperatingSystem -and ![Environment]::Is64BitProcess){'Sysnative'}else{'System32'}
$dism=Join-Path $env:SystemRoot ($root64+'\dism.exe')
$statusCodes=@{Ready=0;NeedsSource=10;NeedsAdmin=11;RestartRequired=12;NeedsSettings=13;Canceled=14;Error=1}

function Set-Outcome([string]$Status,[string]$Message){
    $result.Status=$Status; $result.Code=$statusCodes[$Status]; $result.Message=$Message
    $result.RestartRequired=$Status -eq 'RestartRequired'
}
function RegValue([string]$Path,[string]$Name) {
    [Microsoft.Win32.Registry]::GetValue(('HKEY_LOCAL_MACHINE\'+$Path.Substring(6)), $Name, $null)
}
function Get-BootIdentity {
    $ids=@('V1')
    try {
        $boot=RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters' 'BootId'
        if($boot -is [int] -or $boot -is [long]){$ids+=('B:'+[string]$boot)}
    } catch {}
    try {
        $bootTime=(Get-CimInstance -ClassName Win32_OperatingSystem -Property LastBootUpTime -OperationTimeoutSec 4 -ErrorAction Stop).LastBootUpTime
        if($bootTime -is [datetime]){$ids+=('T:'+$bootTime.ToUniversalTime().ToString('yyyyMMddHHmmss',[Globalization.CultureInfo]::InvariantCulture))}
    } catch {}
    return $ids
}
function Write-InstallMarker([string[]]$Boot) {
    # The HKLM parent inherits machine permissions. The marker itself is removed by
    # Windows when the hive unloads, including on a full restart. Inspect only reads.
    $parent=[Microsoft.Win32.Registry]::LocalMachine.CreateSubKey($markerParent)
    try {
        $key=$parent.CreateSubKey('PendingLocalInstall',$true,[Microsoft.Win32.RegistryOptions]::Volatile)
        try {$key.SetValue('BootSession',$Boot,[Microsoft.Win32.RegistryValueKind]::MultiString)}
        finally {$key.Dispose()}
    } finally {$parent.Dispose()}
}
function Test-InstallRestartPending {
    $stored=@(RegValue ('HKLM:\'+$markerParent+'\PendingLocalInstall') 'BootSession')
    if($stored -notcontains 'V1'){return $false}
    $current=@(Get-BootIdentity)
    foreach($prefix in @('B:*','T:*')){
        $old=@($stored -like $prefix); $now=@($current -like $prefix)
        if($old.Count -and $now.Count){return $old[0] -eq $now[0]}
    }
    # The OS-managed volatile key also works when CIM and the optional BootId
    # value are unavailable. It remains present only for this boot.
    return $true
}
function Is-Administrator {
    $id=[Security.Principal.WindowsIdentity]::GetCurrent()
    try { (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) }
    finally { $id.Dispose() }
}
function Test-LoopbackPort([int]$Port) {
    foreach($ip in @([Net.IPAddress]::Loopback,[Net.IPAddress]::IPv6Loopback)){
        $client=$null;$op=$null
        try {
            $client=New-Object Net.Sockets.TcpClient($ip.AddressFamily)
            $op=$client.BeginConnect($ip,$Port,$null,$null)
            if($op.AsyncWaitHandle.WaitOne(750)){ $client.EndConnect($op);return $true }
        } catch {} finally {if($op){$op.AsyncWaitHandle.Close()};if($client){$client.Close()}}
    }
    return $false
}
function Read-PortalState([switch]$SkipConnection) {
    $result.DeveloperMode=(RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' 'AllowDevelopmentWithoutDevLicense') -eq 1
    $policy=RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Appx' 'AllowDevelopmentWithoutDevLicense'
    if($null -ne $policy){$result.DeveloperMode=$policy -eq 1}
    $s=Get-Service -Name WebManagement -ErrorAction SilentlyContinue
    $result.ServiceState=if($s){$s.Status.ToString()}else{'Missing'}
    $start=RegValue 'HKLM:\SYSTEM\CurrentControlSet\Services\WebManagement' 'Start'
    $result.StartType=switch($start){2{'Automatic'} 3{'Manual'} 4{'Disabled'} default{'Unknown'}}
    $port=RegValue $webKey 'HttpsPort'
    $result.PortalAddress='';$result.PortReachable=$false
    if($port -is [int] -and $port -gt 0 -and $port -le 65535){
        $result.PortalAddress="https://localhost:$port"
        if(!$SkipConnection -and $result.ServiceState -eq 'Running'){$result.PortReachable=Test-LoopbackPort $port}
    }
}
function Invoke-Servicing([string[]]$Options) {
    $lines=@(& $dism /English /Online @Options 2>&1)
    $exitCode=$LASTEXITCODE
    $hex='0x{0:X8}' -f ([int64]$exitCode -band 4294967295)
    [pscustomobject]@{Exit=$exitCode;Hex=$hex;Text=($lines -join [Environment]::NewLine)}
}
function Read-Capability([bool]$Admin) {
    if($Admin){
        $query=Invoke-Servicing @('/Get-CapabilityInfo',('/CapabilityName:'+$capability))
        if($query.Exit -ne 0){
            $result.NativeCode=$query.Hex
            throw "DISM 无法读取此系统中的开发者组件（$($query.Hex)）。请查看 %WINDIR%\Logs\DISM\dism.log。"
        }
        if($query.Text -notmatch '(?im)^\s*State\s*:\s*([^\r\n]+)'){throw 'DISM 未返回可识别的组件状态。'}
        $result.CapabilityState=($Matches[1].Trim() -replace '\s+','')
        $result.CapabilityEvidence='DISM /Get-CapabilityInfo'
        return
    }
    $index=Get-Item -LiteralPath ($cbs+'\CapabilityIndex\Tools.DeveloperMode.Core') -ErrorAction SilentlyContinue
    if($index){
        foreach($name in $index.GetValueNames()){
            if($name -notlike ('Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~'+$result.Architecture+'~~*')){continue}
            $state=RegValue ($cbs+'\Packages\'+$name) 'CurrentState'
            if($state -eq 112){
                $result.CapabilityState='Installed';$result.CapabilityEvidence='Windows CBS 已登记安装包（CurrentState=112） '+$name
                return
            }
            # CBS may register transient intermediate states. DISM is authoritative.
            if($null -ne $state -and $state -ne 0){
                $result.CapabilityState='Unknown';$result.CapabilityEvidence="CBS 包状态 $state，需要管理员运行 DISM 核实。"
                return
            }
        }
    }
    if($result.ServiceState -ne 'Missing' -and (Test-Path -LiteralPath (Join-Path $env:SystemRoot ($root64+'\WebManagement.exe')) -PathType Leaf)){
        $result.CapabilityState='Installed';$result.CapabilityEvidence='根据 WebManagement 服务与系统程序推断，未经 DISM 查询。'
    }else{
        $result.CapabilityState='NotPresent';$result.CapabilityEvidence='普通用户检测未发现完整门户组件，管理员安装前将以 DISM 复核。'
    }
}
function Find-Repository([string]$Base) {
    $cab='Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~'+$result.Architecture+'~~.cab'
    foreach($dir in @((Join-Path $Base 'LanguagesAndOptionalFeatures'),$Base)){
        if(Test-Path -LiteralPath (Join-Path $dir $cab) -PathType Leaf){ return $dir }
    }
}
function Resolve-Source([string]$Path) {
    if(!$Path){
        foreach($drive in [IO.DriveInfo]::GetDrives()){
            if($drive.DriveType -ne [IO.DriveType]::CDRom -or !$drive.IsReady){continue}
            $found=Find-Repository $drive.RootDirectory.FullName
            if($found){return $found}
        }
        return
    }
    $item=Get-Item -LiteralPath $Path -ErrorAction Stop
    if($item.PSProvider.Name -ne 'FileSystem'){throw '请选择 Windows 文件系统上的目录或 ISO 镜像。'}
    if($item.PSIsContainer){return (Find-Repository $item.FullName)}
    if($item.Extension -ine '.iso'){throw '单个文件必须是 Windows 语言和可选功能 ISO 镜像。'}
    $image=Get-DiskImage -ImagePath $item.FullName -ErrorAction Stop
    if(!$image.Attached){
        $image=Mount-DiskImage -ImagePath $item.FullName -StorageType ISO -Access ReadOnly -PassThru -ErrorAction Stop
        $script:mountedHere=$item.FullName
    }
    for($i=0;$i -lt 12;$i++){
        $volumes=@($image | Get-Volume -ErrorAction SilentlyContinue)
        foreach($volume in $volumes){
            $base=if($volume.DriveLetter){[string]$volume.DriveLetter+':\'}else{$volume.Path}
            if($base){$found=Find-Repository $base;if($found){return $found}}
        }
        if($volumes.Count -gt 0){break};Start-Sleep -Milliseconds 400
    }
}
function Complete-Portal([bool]$Admin) {
    $result.Stage='检测设备门户'
    Read-PortalState
    if(!$result.DeveloperMode){Set-Outcome NeedsSettings '打开 Windows 开发者设置，开启「开发人员模式」，再开启「设备门户」并按提示设置认证。';return}
    if($result.ServiceState -eq 'Missing' -or $result.StartType -eq 'Disabled'){
        Set-Outcome NeedsSettings '开发者组件已安装。请在 Windows 开发者设置中开启「设备门户」，并按系统提示设置认证。';return
    }
    if($result.ServiceState -ne 'Running'){
        if($result.StartType -ne 'Automatic'){
            Set-Outcome NeedsSettings '服务尚未运行，未能确认设备门户开关已打开。请在 Windows 开发者设置中开启「设备门户」，完成门户认证设置。';return
        }
        if($Mode -eq 'Inspect' -or !$Admin){Set-Outcome NeedsAdmin '设备门户服务已登记但未运行。点自动配置，让管理员启动已配置的服务。';return}
        $result.Stage='启动设备门户服务'
        $service=Get-Service -Name WebManagement
        if($service.Status -ne 'StartPending'){Start-Service -Name WebManagement -ErrorAction Stop}
        $service.WaitForStatus('Running',[TimeSpan]::FromSeconds(18))
        $notes.Add('已启动 WebManagement 服务。')
        for($i=0;$i -lt 12;$i++){Read-PortalState;if($result.PortReachable){break};Start-Sleep -Milliseconds 400}
    }
    if(!$result.PortalAddress -or !$result.PortReachable){
        Set-Outcome NeedsSettings '设备门户服务已登记，但尚未确认本机 HTTPS 端口可连接。请在 Windows 设置中核对设备门户开关及显示的 HTTPS 网址，稍后重新检测。';return
    }
    Set-Outcome Ready ('设备门户服务正在运行，本机端口可连接。请使用「测试连接」核对证书和门户凭据。 '+$result.PortalAddress)
}
function Run-Setup {
    if($Mode -notin @('Inspect','Configure')){throw 'Mode 必须是 Inspect 或 Configure。'}
    if([Environment]::Is64BitOperatingSystem -and ![Environment]::Is64BitProcess){throw '请使用 64 位 Windows PowerShell 运行配置脚本。'}
    if((RegValue $osKey 'InstallationType') -ne 'Client'){throw '仅支持 Windows 客户端桌面版本。'}
    $result.Build=[string](RegValue $osKey 'CurrentBuildNumber')+'.'+[string](RegValue $osKey 'UBR')
    $result.Architecture=([string](RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment' 'PROCESSOR_ARCHITECTURE')).ToLowerInvariant()
    if($result.Architecture -notin @('amd64','arm64','x86')){throw '无法识别本机 Windows 处理器架构。'}
    $admin=Is-Administrator
    if(Test-InstallRestartPending){
        $result.Stage='等待安装后重启'
        try {Read-PortalState -SkipConnection; Read-Capability $admin}
        catch {$notes.Add('当前组件状态暂不可读，将在重启后重新检测。')}
        Set-Outcome RestartRequired ('本次 Windows 启动期间已安装开发者组件。'+$restartSteps);return
    }
    Read-PortalState
    Read-Capability $admin
    if($result.CapabilityState -in @('InstallPending','UninstallPending')){
        Set-Outcome RestartRequired 'Windows 正在等待重启以完成开发者组件更改。请保存工作并重启，之后再次检测。';return
    }
    if($result.CapabilityState -eq 'Installed'){Complete-Portal $admin;return}
    if($result.CapabilityState -eq 'Unknown' -and !$admin){Set-Outcome NeedsAdmin 'Windows 组件状态需管理员权限核实。点自动配置以继续检测。';return}
    if($result.CapabilityState -notin @('NotPresent','Staged','Removed')){throw ('Windows 返回了未就绪的组件状态：'+$result.CapabilityState)}
    if($Mode -eq 'Inspect'){Set-Outcome NeedsSource '需要 Windows 开发者组件。请使用与本机匹配的离线组件源。';return}
    if(!$admin){Set-Outcome NeedsAdmin '安装 Windows 开发者组件需要管理员权限。';return}
    $result.Stage='选择离线组件源'
    $result.Source=$SourcePath
    try {$repo=Resolve-Source $SourcePath}
    catch {Set-Outcome NeedsSource ('无法读取所选组件源。'+$_.Exception.Message);return}
    if(!$repo){Set-Outcome NeedsSource ('未找到适合 '+$result.Architecture+' 的开发者组件 CAB。请选择匹配版本的 Windows 语言和可选功能镜像或其目录。');return}
    $result.Source=$repo
    $result.Stage='核对离线组件适用性'
    $prefix='Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~'+$result.Architecture+'~~'
    $package=Invoke-Servicing @('/Get-PackageInfo',('/PackagePath:'+(Join-Path $repo ($prefix+'.cab'))))
    if($package.Exit -ne 0 -or $package.Text -notmatch ('(?im)^\s*Package Identity\s*:\s*'+[regex]::Escape($prefix)+'[\d.]+\s*$') -or
        $package.Text -notmatch '(?im)^\s*Applicable\s*:\s*Yes\s*$'){
        $result.NativeCode=$package.Hex
        Set-Outcome NeedsSource ('DISM 未确认所选 CAB 的组件标识、架构和适用性。请换用与本机 Windows 对应的语言和可选功能镜像。 '+$package.Hex);return
    }
    $notes.Add('已使用 DISM 核对组件标识、架构及适用性。')
    $result.Stage='安装离线开发者组件'
    $install=Invoke-Servicing @('/Add-Capability',('/CapabilityName:'+$capability),('/Source:'+$repo),'/LimitAccess','/NoRestart')
    $result.NativeCode=$install.Hex
    if($install.Exit -notin @(0,3010)){
        if($install.Hex -in @('0x000004C7','0x800704C7','0x000003E3','0x800703E3')){Set-Outcome Canceled 'Windows 已取消组件安装。可重新检测组件状态。';return}
        if($install.Hex -in @('0x800F081F','0x800F081E','0x800F0906','0x800F0831')){
            Set-Outcome NeedsSource ('离线组件源不适用或缺少依赖。请核对 Windows 版本、架构和镜像。DISM '+$install.Hex);return
        }
        throw ('离线安装失败。DISM '+$install.Hex+'，请查看 %WINDIR%\Logs\DISM\dism.log。')
    }
    $result.Stage='等待安装后重启'
    $notes.Add('DISM 已从离线源完成组件安装，退出码 '+$install.Exit+'。')
    $result.CapabilityState=if($install.Exit -eq 3010){'InstallPending'}else{'Installed'}
    $result.CapabilityEvidence='DISM /Add-Capability 返回 '+$install.Exit
    $warning=''
    try {Write-InstallMarker @(Get-BootIdentity)}
    catch {
        $warning=' 未能保存跨程序启动的重启提醒，请按上述步骤手动重启。'
        $notes.Add('保存重启提醒失败。'+$_.Exception.Message)
    }
    Set-Outcome RestartRequired ('本机开发者组件已完成安装。'+$restartSteps+$warning)
}
try {Run-Setup}
catch {Set-Outcome Error ('配置失败。'+$_.Exception.Message)}
finally {
    if($mountedHere){
        try {Dismount-DiskImage -ImagePath $mountedHere -ErrorAction Stop | Out-Null}
        catch {$notes.Add('组件源挂载尚未解除，可在文件资源管理器中弹出该 ISO。')}
    }
}
$result.Actions=$notes.ToArray()
$notes.Insert(0,('Windows '+$result.Build+' '+$result.Architecture+'；组件状态 '+$result.CapabilityState+'；'+$result.CapabilityEvidence))
$notes.Add(('WebManagement 服务 '+$result.ServiceState+'；启动方式 '+$result.StartType+'。'))
$result.Details=[string]::Join([Environment]::NewLine,$notes)
[Console]::WriteLine(($result | ConvertTo-Json -Depth 3 -Compress))
exit $result.Code
