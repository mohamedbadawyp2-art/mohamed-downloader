$ErrorActionPreference = "Stop"
$proj = "c:\Users\mobad\Downloads\67676767\mohamed-downloader"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$fxDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"

$icoPath = Join-Path $proj "app.ico"
$distDir = Join-Path $proj "dist\package"
if (Test-Path $distDir) { Remove-Item -Recurse -Force $distDir }
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

Write-Output "1. Compiling pure native WPF MohamedDownloader.exe..."
$appOut = Join-Path $distDir "MohamedDownloader.exe"
& $csc /nologo /target:winexe /optimize+ `
    "/win32icon:$icoPath" `
    "/win32manifest:$proj\NativeApp\app.manifest" `
    "/out:$appOut" `
    "/r:$wpfDir\PresentationFramework.dll" `
    "/r:$wpfDir\PresentationCore.dll" `
    "/r:$wpfDir\WindowsBase.dll" `
    "/r:$fxDir\System.Xaml.dll" `
    "/r:$fxDir\System.Web.Extensions.dll" `
    "/r:$fxDir\System.IO.Compression.dll" `
    "/r:$fxDir\System.IO.Compression.FileSystem.dll" `
    "/r:$fxDir\System.Windows.Forms.dll" `
    "/r:$fxDir\System.Drawing.dll" `
    "$proj\NativeApp\Models.cs" `
    "$proj\NativeApp\ComponentManager.cs" `
    "$proj\NativeApp\HttpTurboEngine.cs" `
    "$proj\NativeApp\VideoAndTorrentEngines.cs" `
    "$proj\NativeApp\IpcAndIntegration.cs" `
    "$proj\NativeApp\ThemeAndControls.cs" `
    "$proj\NativeApp\Dialogs.cs" `
    "$proj\NativeApp\MainWindow.cs"

if ($LASTEXITCODE -ne 0) { throw "MohamedDownloader.exe compilation failed!" }

Copy-Item $icoPath (Join-Path $distDir "app.ico") -Force
Copy-Item $appOut (Join-Path $proj "MohamedDownloader.exe") -Force
Copy-Item -Recurse -Force (Join-Path $proj "browser-extension") (Join-Path $distDir "browser-extension")

# Generate Microsoft Store Assets
$storeAssets = Join-Path $proj "StorePackage\Assets"
New-Item -ItemType Directory -Force -Path $storeAssets | Out-Null
Copy-Item (Join-Path $proj "browser-extension\icon48.png") (Join-Path $storeAssets "Square44x44Logo.png") -Force
Copy-Item (Join-Path $proj "browser-extension\icon128.png") (Join-Path $storeAssets "Square150x150Logo.png") -Force
Copy-Item (Join-Path $proj "browser-extension\icon128.png") (Join-Path $storeAssets "StoreLogo.png") -Force
Copy-Item (Join-Path $proj "browser-extension\icon128.png") (Join-Path $storeAssets "Wide310x150Logo.png") -Force

Write-Output "2. Compiling Uninstall.exe..."
$uninstOut = Join-Path $distDir "Uninstall.exe"
& $csc /nologo /target:winexe /optimize+ "/win32icon:$icoPath" "/out:$uninstOut" `
    "/r:$fxDir\System.Windows.Forms.dll" `
    "$proj\Installer\UninstallerMain.cs"
if ($LASTEXITCODE -ne 0) { throw "Uninstall.exe compilation failed!" }

Write-Output "3. Packaging payload.zip and compiling MohamedDownloader-2.0-Setup.exe..."
Add-Type -AssemblyName System.IO.Compression.FileSystem
$payloadZip = Join-Path $proj "dist\payload.zip"
if (Test-Path $payloadZip) { Remove-Item -Force $payloadZip }
[System.IO.Compression.ZipFile]::CreateFromDirectory($distDir, $payloadZip)

$setupOut = Join-Path $proj "MohamedDownloader-2.0-Setup.exe"
& $csc /nologo /target:winexe /optimize+ `
    "/win32icon:$icoPath" `
    "/out:$setupOut" `
    "/resource:$payloadZip,MohamedDownloaderSetup.payload.zip" `
    "/r:$wpfDir\PresentationFramework.dll" `
    "/r:$wpfDir\PresentationCore.dll" `
    "/r:$wpfDir\WindowsBase.dll" `
    "/r:$fxDir\System.Xaml.dll" `
    "/r:$fxDir\System.IO.Compression.dll" `
    "/r:$fxDir\System.IO.Compression.FileSystem.dll" `
    "/r:$fxDir\Microsoft.CSharp.dll" `
    "$proj\Installer\SetupMain.cs"
if ($LASTEXITCODE -ne 0) { throw "Setup.exe compilation failed!" }

Get-Item $appOut, $setupOut | Select-Object Name, Length, FullName | Format-Table -AutoSize
Write-Output "ALL NATIVE BINARIES BUILT SUCCESSFULLY!"
