<#
.SYNOPSIS
读取本机配置，或在授权后使用随应用提供的离线开发者组件。
.DESCRIPTION
Inspect 不更改系统。Configure 只使用匹配本机且通过校验的内置包。
用户在 Windows 设置中设置门户身份验证。脚本不设置账号、密码或登录项，不会重启电脑。
#>
param(
    [ValidateSet('Inspect','Configure')][string]$Mode='Inspect',
    [string]$Bundled='',
    [string]$WebDriver=''
)

$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
[Console]::OutputEncoding=New-Object System.Text.UTF8Encoding($false)
# Prefer Windows' own modules even when launched elevated from another program.
$env:PSModulePath=(Join-Path $PSHOME 'Modules')+';'+(Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\Modules')
$capability='Tools.DeveloperMode.Core~~~~0.0.1.0'
$webDriverCapability='Microsoft.WebDriver~~~~0.0.1.0'
$cbs='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing'
$webKey='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WebManagement\Service'
$osKey='HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$markerParent='SOFTWARE\BinhaiRun\DevicePortalSetup'
$restartSteps='Windows 需要重启才能完成组件更改。请先保存工作，再重启电脑。如果电源菜单有「更新并重启」，请选择该项。登录后继续配置。'
$notes=New-Object 'System.Collections.Generic.List[string]'
$result=[ordered]@{Status='Error';Code=1;Stage='检测系统';Message='';Details='';CapabilityName=$capability;
    CapabilityState='Unknown';CapabilityEvidence='';Build='';Architecture='';DeveloperMode=$false;
    ServiceState='Missing';StartType='';PortalAddress='';PortReachable=$false;RestartRequired=$false;Source='';NativeCode=''}
$root64=if([Environment]::Is64BitOperatingSystem -and ![Environment]::Is64BitProcess){'Sysnative'}else{'System32'}
$dism=Join-Path $env:SystemRoot ($root64+'\dism.exe')
$statusCodes=@{Ready=0;NeedsSource=10;NeedsAdmin=11;RestartRequired=12;NeedsSettings=13;Canceled=14;Unsupported=15;Blocked=16;Starting=17;Error=1}

function Set-Outcome([string]$Status,[string]$Message){
    $result.Status=$Status; $result.Code=$statusCodes[$Status]; $result.Message=$Message
    $result.RestartRequired=$Status -eq 'RestartRequired'
}
function RegValue([string]$Path,[string]$Name) {
    [Microsoft.Win32.Registry]::GetValue(('HKEY_LOCAL_MACHINE\'+$Path.Substring(6)), $Name, $null)
}
function Get-BootIdentity {
    # V1 was written even when Windows had not requested a restart.
    $ids=@('V2')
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
    if($stored -notcontains 'V2'){return $false}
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
function Get-CapabilityState([string]$Name) {
    $query=Invoke-Servicing @('/Get-CapabilityInfo',('/CapabilityName:'+$Name))
    if($query.Exit -ne 0){
        $result.NativeCode=$query.Hex
        throw "DISM 无法读取组件 $Name（$($query.Hex)）。请查看 %WINDIR%\Logs\DISM\dism.log。"
    }
    if($query.Text -notmatch '(?im)^\s*State\s*:\s*([^\r\n]+)'){throw 'DISM 未返回可识别的组件状态。'}
    return ($Matches[1].Trim() -replace '\s+','')
}
function Read-Capability([bool]$Admin) {
    if($Admin){
        $result.CapabilityState=Get-CapabilityState $capability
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
function Get-Digest($Data) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try {return [BitConverter]::ToString($sha.ComputeHash($Data)).Replace('-','')}
    finally {$sha.Dispose()}
}
function Install-BundledComponent {
    if($Mode -ne 'Configure' -or !(Is-Administrator)){throw '需要管理员授权才能安装组件。'}
    if(!(Test-BundleSupport)){throw '内置开发者组件与本机 Windows 不匹配，已停止安装。'}
    $result.Stage='校验内置组件'
    $result.Source='程序内置的开发者组件和 WebDriver（x64，基线 26100）'
    $packages=@(
        [pscustomobject]@{
            Name='开发者组件';Identity='Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~amd64~~'
            Data=$Bundled;Length=4190121;Hash='F3651249F6595E79882DBBFBADEE88F5AB3C039DBB9BB7A33A099ECC92CF9204'
            File=$null;Handle=$null
        }
        [pscustomobject]@{
            Name='WebDriver';Identity='Microsoft-WebDriver-Package~31bf3856ad364e35~amd64~~'
            Data=$WebDriver;Length=184712;Hash='A57827455E0A441AFE4E3D508E8B5613711183985FC96A896AE7D30DA907652C'
            File=$null;Handle=$null
        }
    )
    foreach($p in $packages){
        if([string]::IsNullOrEmpty($p.Data)){throw "缺少内置的$($p.Name)包。请从模拟器点「一键配置」。"}
        try {$p.Data=[Convert]::FromBase64String($p.Data)}
        catch {throw "内置的$($p.Name)包无法读取。请重新取得完整安装包。"}
        if($p.Data.Length -ne $p.Length -or (Get-Digest $p.Data) -cne $p.Hash){
            throw "内置的$($p.Name)包校验失败。请重新取得完整安装包。"
        }
    }
    $parent=[IO.Path]::Combine([Environment]::GetFolderPath('Windows'),'Temp')
    $temp=Get-Item -LiteralPath $parent -Force
    if($temp.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Windows 临时目录被重定向，已停止安装。'}
    $dir=Join-Path $parent ('BUPT-Portal-'+[Guid]::NewGuid().ToString('N'))
    # Windows\Temp can grant ordinary users permission to create files in inherited
    # subdirectories. Give only SYSTEM and administrators access from creation.
    $acl=New-Object Security.AccessControl.DirectorySecurity
    $acl.SetSecurityDescriptorSddlForm('D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)')
    if(Test-Path -LiteralPath $dir){throw '本地组件目录已存在，已停止安装。'}
    $created=[IO.Directory]::CreateDirectory($dir,$acl)
    if($created.FullName -ne $dir -or ($created.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        !$created.GetAccessControl().AreAccessRulesProtected){throw '无法准备受保护的本地组件目录。'}
    try {
        foreach($p in $packages){
            $file=Join-Path $dir ($p.Identity+'.cab')
            $writer=[IO.File]::Open($file,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
            try {
                $p.File=$file
                $writer.Write($p.Data,0,$p.Data.Length)
                $writer.Flush($true)
            } finally {$writer.Dispose()}
            # Recheck the bytes through the read-only handle kept open during DISM.
            $p.Handle=[IO.File]::Open($file,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
            if($p.Handle.Length -ne $p.Length -or (Get-Digest $p.Handle) -cne $p.Hash){
                throw "写入$($p.Name)包后校验失败。"
            }
        }
        $result.Stage='核对组件适用性'
        $driverState=Get-CapabilityState $webDriverCapability
        if($driverState -in @('InstallPending','UninstallPending')){
            Set-Outcome RestartRequired $restartSteps
            return
        }
        foreach($p in $packages){
            if($p.Name -eq 'WebDriver' -and $driverState -eq 'Installed'){
                $notes.Add('Windows 已安装 WebDriver，将沿用系统版本。')
                continue
            }
            $info=Invoke-Servicing @('/Get-PackageInfo',('/PackagePath:'+$p.File))
            $identity=[regex]::Escape($p.Identity+'10.0.26100.1')
            if($info.Exit -ne 0 -or $info.Text -notmatch ('(?im)^\s*Package Identity\s*:\s*'+$identity+'\s*$') -or
                $info.Text -notmatch '(?im)^\s*Applicable\s*:\s*Yes\s*$'){
                $result.NativeCode=$info.Hex
                Set-Outcome Unsupported "当前 Windows 不接受内置的$($p.Name)包。请在 Windows 设置中配置设备门户，再点「重新检测」。"
                return
            }
        }
        $notes.Add('已校验两个内置包的 SHA-256，并核对系统适用性。')
        $result.Stage='安装离线组件'
        # Windows resolves the WebDriver dependency from the same local source.
        $install=Invoke-Servicing @('/Add-Capability',('/CapabilityName:'+$capability),('/Source:'+$dir),'/LimitAccess','/NoRestart')
        $result.NativeCode=$install.Hex
        if($install.Exit -notin @(0,3010)){
            if($install.Hex -in @('0x000004C7','0x800704C7','0x000003E3','0x800703E3')){
                Set-Outcome Canceled 'Windows 已取消操作，稍后可重新检测。';return
            }
            throw "Windows 未能安装内置组件（DISM $($install.Hex)）。请检查 Windows 更新是否已完成，再点「重新检测」。详细信息见 %WINDIR%\Logs\DISM\dism.log。"
        }
    }
    finally {
        foreach($p in $packages){
            if($null -ne $p.Handle){$p.Handle.Dispose()}
            if($null -ne $p.File){
                try {[IO.File]::Delete($p.File)} catch {$notes.Add("$($p.Name)包正在使用，本次临时文件暂时保留。")}
            }
        }
        try {[IO.Directory]::Delete($dir,$false)} catch {$notes.Add('组件临时目录仍在使用。')}
    }

    $result.Stage='确认内置组件状态'
    $restart=$install.Exit -eq 3010
    try {
        Read-PortalState -SkipConnection
        Read-Capability $true
        $restart=$restart -or $result.CapabilityState -in @('InstallPending','UninstallPending')
        $driverState=Get-CapabilityState $webDriverCapability
        $restart=$restart -or $driverState -in @('InstallPending','UninstallPending')
    } catch {
        if(!$restart){throw}
        $result.NativeCode=$install.Hex
        $notes.Add('Windows 要求重启，组件状态将在重启后重新检测。')
    }
    if($restart){
        $result.Stage='等待重启'
        try {Write-InstallMarker @(Get-BootIdentity)}
        catch {$notes.Add('无法记录重启状态，请重启后再继续。')}
        Set-Outcome RestartRequired $restartSteps
        try {Open-DeveloperMode}
        catch {$notes.Add('开发人员模式需要你在重启后确认。')}
        return
    }
    if($result.CapabilityState -ne 'Installed'){
        throw 'Windows 尚未确认开发者组件已安装。请稍后点「重新检测」，或先完成待处理的 Windows 更新。'
    }
    if($driverState -ne 'Installed'){
        throw 'Windows 尚未确认 WebDriver 已安装。请先完成待处理的 Windows 更新，再点「重新检测」。'
    }
    $notes.Add('开发者组件和 WebDriver 已通过离线安装检查。')
    Complete-Portal $true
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
    $authorizer=RegValue $webKey 'UseDefaultAuthorizer'
    if($authorizer -isnot [int] -or $authorizer -ne 1){
        Set-Outcome NeedsSettings '请开启设备门户的「身份验证」，设置并保存用户名和密码。';return
    }
    if($result.ServiceState -eq 'Stopped' -and $result.StartType -eq 'Automatic'){
        if($Mode -eq 'Inspect' -or !$Admin){Set-Outcome NeedsAdmin '设备门户已配置，但服务还未启动。确认后可启动服务。';return}
        $result.Stage='启动设备门户服务'
        $service=Get-Service -Name WebManagement
        if($service.Status -eq 'Stopped'){
            $service.Start()
            $notes.Add('已请求启动设备门户服务。')
        }
        Read-PortalState
    }
    if($result.ServiceState -eq 'StartPending' -or ($result.ServiceState -eq 'Running' -and !$result.PortReachable)){
        $result.Stage='等待本机 HTTPS 端口'
        Set-Outcome Starting '设备门户正在启动，正在等待本机 HTTPS 端口就绪。';return
    }
    if($result.ServiceState -ne 'Running' -or !$result.PortalAddress -or !$result.PortReachable){
        Set-Outcome NeedsSettings '请在 Windows 设置中确认设备门户已开启，保留身份验证并保存门户账号，再点「重新检测」。';return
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
    Read-PortalState -SkipConnection
    if($result.ServiceState -in @('Running','StartPending') -and $result.DeveloperMode){
        $result.CapabilityState='Installed'
        $result.CapabilityEvidence='根据正在运行或启动的 WebManagement 服务判断。'
        Complete-Portal $admin
        return
    }
    Read-Capability $admin
    if($result.CapabilityState -in @('InstallPending','UninstallPending')){
        Set-Outcome RestartRequired $restartSteps;return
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
