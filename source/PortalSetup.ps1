<#
.SYNOPSIS
读取本机配置，或在授权后使用随应用提供的离线开发者组件。
.DESCRIPTION
Inspect 不更改系统。Configure 只使用匹配本机且通过校验的内置包。
用户在 Windows 设置中设置门户身份验证。脚本不设置账号、密码或登录项，不会重启电脑。
#>
param([ValidateSet('Inspect','Configure')][string]$Mode='Inspect', [string]$Bundled='')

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
$restartSteps='离线组件已安装。请先保存工作，重启 Windows 后继续。'
$notes=New-Object 'System.Collections.Generic.List[string]'
$result=[ordered]@{Status='Error';Code=1;Stage='检测系统';Message='';Details='';CapabilityName=$capability;
    CapabilityState='Unknown';CapabilityEvidence='';Build='';Architecture='';DeveloperMode=$false;
    ServiceState='Missing';StartType='';PortalAddress='';PortReachable=$false;RestartRequired=$false;Source='';NativeCode=''}
$root64=if([Environment]::Is64BitOperatingSystem -and ![Environment]::Is64BitProcess){'Sysnative'}else{'System32'}
$dism=Join-Path $env:SystemRoot ($root64+'\dism.exe')
$statusCodes=@{Ready=0;NeedsSource=10;NeedsAdmin=11;RestartRequired=12;NeedsSettings=13;Canceled=14;Unsupported=15;Blocked=16;Error=1}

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
function Test-BundleSupport {
    $lab=[string](RegValue $osKey 'BuildLabEx')
    if($result.Architecture -ne 'amd64' -or $lab -notmatch '^26100\.\d+\.amd64fre\.'){return $false}
    $dir=Join-Path $env:SystemRoot 'servicing\Packages'
    return [bool](Get-ChildItem -LiteralPath $dir -Filter 'Microsoft-Windows-Client-Features-Package~31bf3856ad364e35~amd64~~10.0.26100.*.mum' -File -ErrorAction SilentlyContinue | Select-Object -First 1)
}
function Open-DeveloperMode {
    if($result.DeveloperMode){return}
    if($Mode -ne 'Configure' -or !(Is-Administrator)){throw '请先确认管理员授权。'}
    $policy=RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Appx' 'AllowDevelopmentWithoutDevLicense'
    if($null -ne $policy -and $policy -ne 1){throw '系统策略已限制开发人员模式。请联系设备管理员。'}
    $result.Stage='启用开发人员模式'
    $k=[Microsoft.Win32.Registry]::LocalMachine.CreateSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock')
    try {$k.SetValue('AllowDevelopmentWithoutDevLicense',1,[Microsoft.Win32.RegistryValueKind]::DWord)}
    finally {$k.Dispose()}
    Read-PortalState -SkipConnection
    if(!$result.DeveloperMode){throw '请在 Windows 设置中确认开发人员模式已开启。'}
    $notes.Add('已开启开发人员模式。')
}
function Install-BundledComponent {
    if($Mode -ne 'Configure' -or !(Is-Administrator)){throw '需要管理员授权才能安装组件。'}
    if(!(Test-BundleSupport)){throw '内置开发者组件与本机 Windows 不匹配，已停止安装。'}
    $result.Stage='校验内置组件'
    $result.Source='程序内置的离线组件（x64，基线 26100）'
    if([string]::IsNullOrEmpty($Bundled)){throw '没有收到内置组件。请从模拟器点「一键配置」。'}
    $cab=[Convert]::FromBase64String($Bundled)
    $sha=[Security.Cryptography.SHA256]::Create()
    try {$hash=[BitConverter]::ToString($sha.ComputeHash($cab)).Replace('-','')}
    finally {$sha.Dispose()}
    if($cab.Length -ne 4190121 -or $hash -cne 'F3651249F6595E79882DBBFBADEE88F5AB3C039DBB9BB7A33A099ECC92CF9204'){
        throw '内置组件损坏。请重新取得完整安装包。'
    }
    $parent=[IO.Path]::Combine([Environment]::GetFolderPath('Windows'),'Temp')
    $temp=Get-Item -LiteralPath $parent -Force
    if($temp.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Windows 临时目录被重定向，已停止安装。'}
    $dir=Join-Path $parent ('BUPT-Portal-'+[Guid]::NewGuid().ToString('N'))
    $prefix='Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~amd64~~'
    $file=Join-Path $dir ($prefix+'.cab')
    $created=New-Item -Path $dir -ItemType Directory -ErrorAction Stop
    if($created.FullName -ne $dir -or ($created.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw '无法准备本地组件目录。'}
    $handle=$null
    try {
        $handle=[IO.File]::Open($file,[IO.FileMode]::CreateNew,[IO.FileAccess]::ReadWrite,[IO.FileShare]::Read)
        $handle.Write($cab,0,$cab.Length)
        $handle.Flush($true)
        $handle.Dispose()
        $handle=[IO.File]::Open($file,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
        $same=[Security.Cryptography.SHA256]::Create()
        try {if([BitConverter]::ToString($same.ComputeHash($handle)).Replace('-','') -cne $hash){throw '写入组件后校验失败。'}}
        finally {$same.Dispose()}
        $result.Stage='核对组件适用性'
        $package=Invoke-Servicing @('/Get-PackageInfo',('/PackagePath:'+$file))
        if($package.Exit -ne 0 -or $package.Text -notmatch ('(?im)^\s*Package Identity\s*:\s*'+[regex]::Escape($prefix)+'[\d.]+\s*$') -or
            $package.Text -notmatch '(?im)^\s*Applicable\s*:\s*Yes\s*$'){
            $result.NativeCode=$package.Hex
            Set-Outcome Unsupported '当前 Windows 不接受此内置包。请在 Windows 中完成组件配置后，再点「重新检测」。';return
        }
        $notes.Add('内置组件已通过 SHA-256 和系统适用性核对。')
        $result.Stage='安装离线组件'
        $install=Invoke-Servicing @('/Add-Capability',('/CapabilityName:'+$capability),('/Source:'+$dir),'/LimitAccess','/NoRestart')
        $result.NativeCode=$install.Hex
        if($install.Exit -notin @(0,3010)){
            if($install.Hex -in @('0x000004C7','0x800704C7','0x000003E3','0x800703E3')){
                Set-Outcome Canceled 'Windows 已取消操作，稍后可重新检测。';return
            }
            throw ("离线安装未完成。请检查系统组件状态，再点「重新检测」。DISM "+$install.Hex)
        }
        $result.CapabilityState=if($install.Exit -eq 3010){'InstallPending'}else{'Installed'}
        $result.CapabilityEvidence='本机 DISM 返回 '+$install.Exit
        $notes.Add('已完成离线安装。')
        $result.Stage='等待重启'
        try {Write-InstallMarker @(Get-BootIdentity)}
        catch {$notes.Add('无法记录重启状态，请重启后再继续。')}
        Set-Outcome RestartRequired $restartSteps
        try {Open-DeveloperMode}
        catch {$notes.Add('开发人员模式需要你在重启后确认。')}
    }
    finally {
        if($null -ne $handle){
            $handle.Dispose()
            try {[IO.File]::Delete($file)} catch {$notes.Add('组件正在使用，本次临时文件暂时保留。')}
        }
        try {[IO.Directory]::Delete($dir,$false)} catch {$notes.Add('组件临时目录仍在使用。')}
    }
}
function Complete-Portal([bool]$Admin) {
    $result.Stage='检查设备门户'
    if(!$result.DeveloperMode){
        if($Mode -eq 'Inspect' -or !$Admin){Set-Outcome NeedsAdmin '已安装开发者组件。确认后可开启开发人员模式。';return}
        Open-DeveloperMode
    }
    Read-PortalState
    if($result.ServiceState -eq 'Missing' -or $result.StartType -eq 'Disabled'){
        Set-Outcome NeedsSettings '在 Windows 设置里打开「设备门户」，保持「身份验证」开启，设置并保存门户用户名和密码。';return
    }
    if((RegValue $webKey 'UseDefaultAuthorizer') -eq 0){
        Set-Outcome NeedsSettings '请开启设备门户的「身份验证」，设置并保存用户名和密码。';return
    }
    if($result.ServiceState -ne 'Running'){
        if($result.StartType -ne 'Automatic'){
            Set-Outcome NeedsSettings '在 Windows 设置中打开「设备门户」，开启身份验证并设置账号。';return
        }
        if($Mode -eq 'Inspect' -or !$Admin){Set-Outcome NeedsAdmin '设备门户已配置，但服务还未启动。确认后可启动服务。';return}
        $result.Stage='启动设备门户服务'
        $service=Get-Service -Name WebManagement
        if($service.Status -ne 'StartPending'){Start-Service -Name WebManagement -ErrorAction Stop}
        $service.WaitForStatus('Running',[TimeSpan]::FromSeconds(18))
        $notes.Add('已启动现有的设备门户服务。')
        for($i=0;$i -lt 12;$i++){Read-PortalState;if($result.PortReachable){break};Start-Sleep -Milliseconds 400}
    }
    if(!$result.PortalAddress -or !$result.PortReachable){
        Set-Outcome NeedsSettings '本机 HTTPS 端口还未就绪。请确认设备门户已开启，稍等片刻后重新检测。';return
    }
    Set-Outcome Ready '设备门户已开启。正在核对本机 HTTPS 证书。'
}
function Run-Setup {
    if([Environment]::Is64BitOperatingSystem -and ![Environment]::Is64BitProcess){throw '需要 64 位 Windows PowerShell。'}
    if((RegValue $osKey 'InstallationType') -ne 'Client'){throw '仅支持 Windows 桌面客户端。'}
    $result.Build=[string](RegValue $osKey 'CurrentBuildNumber')+'.'+[string](RegValue $osKey 'UBR')
    $result.Architecture=([string](RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment' 'PROCESSOR_ARCHITECTURE')).ToLowerInvariant()
    $admin=Is-Administrator
    if(Test-InstallRestartPending){
        $result.Stage='等待重启'
        Set-Outcome RestartRequired $restartSteps
        return
    }
    Read-PortalState
    if($result.ServiceState -eq 'Running' -and $result.PortReachable -and $result.DeveloperMode){
        $result.CapabilityState='Installed'
        $result.CapabilityEvidence='设备门户服务和本机 HTTPS 端口均可用'
        Complete-Portal $admin
        return
    }
    Read-Capability $admin
    if($result.CapabilityState -in @('InstallPending','UninstallPending')){
        Set-Outcome RestartRequired 'Windows 需要重启才能完成组件更改。请先保存工作。';return
    }
    $policy=RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Appx' 'AllowDevelopmentWithoutDevLicense'
    if($null -ne $policy -and $policy -ne 1){Set-Outcome Blocked '此电脑的策略限制了开发人员模式。请联系设备管理员。';return}
    if($result.CapabilityState -eq 'Installed'){Complete-Portal $admin;return}
    if($result.CapabilityState -eq 'Unknown' -and !$admin){Set-Outcome NeedsAdmin '需要管理员核实组件状态。如组件缺失，只会尝试安装匹配的内置组件。';return}
    if($result.CapabilityState -notin @('NotPresent','Staged','Removed')){throw ('Windows 组件暂不可用。当前状态为 '+$result.CapabilityState)}
    if(!(Test-BundleSupport)){Set-Outcome Unsupported '当前系统与内置包不匹配。请在 Windows 中配置设备门户，完成后重新检测。';return}
    if($Mode -eq 'Inspect' -or !$admin){Set-Outcome NeedsSource '需要安装程序自带的开发者组件。';return}
    Install-BundledComponent
}
try {Run-Setup}
catch {Set-Outcome Error ('配置未完成。'+$_.Exception.Message)}
$result.Actions=$notes.ToArray()
[Console]::WriteLine(($result | ConvertTo-Json -Depth 3 -Compress))
exit $result.Code
