# One-time setup: fetch the official WebView2 SDK NuGet package and
# extract the DLLs into lib\. Only used when the bundled DLLs are missing.
$ErrorActionPreference = "Stop"
$version = "1.0.2903.40"
$url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$pkg = Join-Path $env:TEMP "microsoft.web.webview2.$version.nupkg"
try {
    Invoke-WebRequest -Uri $url -OutFile $pkg -UseBasicParsing
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($pkg)
    $map = @{
        "lib/net462/Microsoft.Web.WebView2.Core.dll" = "lib\Microsoft.Web.WebView2.Core.dll"
        "lib/net462/Microsoft.Web.WebView2.WinForms.dll" = "lib\Microsoft.Web.WebView2.WinForms.dll"
        "runtimes/win-x64/native/WebView2Loader.dll" = "lib\runtimes\win-x64\native\WebView2Loader.dll"
        "runtimes/win-x86/native/WebView2Loader.dll" = "lib\runtimes\win-x86\native\WebView2Loader.dll"
        "runtimes/win-arm64/native/WebView2Loader.dll" = "lib\runtimes\win-arm64\native\WebView2Loader.dll"
        "LICENSE.txt" = "lib\WebView2-LICENSE.txt"
        "NOTICE.txt" = "lib\WebView2-NOTICE.txt"
    }
    foreach ($entry in $zip.Entries) {
        if ($map.ContainsKey($entry.FullName)) {
            $dest = Join-Path $root $map[$entry.FullName]
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $true)
        }
    }
    $zip.Dispose()
    Write-Host "WebView2 SDK DLLs installed into lib\."
} catch {
    Write-Host "WebView2 setup failed: $_"
    Write-Host "The app will still build; preview will use the default browser."
}
