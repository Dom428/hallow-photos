# Builds HallowPhotos.exe with the C# compiler that ships with Windows (.NET Framework 4.8) - nothing to install.
#   .\build.ps1          the app
#   .\build.ps1 -Tests   also tests\PhotosTests.exe: the organiser (staging folder -> <year>\<MM Month>, dates from the phone / EXIF /
#                        the file, never writing over a file, duplicates by SHA-256, safe names, Live photo pairs), the index and the scan
#                        of files you add yourself, albums, EXIF date and GPS from made-up JPEGs, thumbnails, Copy to NAS into a FAKE
#                        NAS folder (copies verified, offline and retry, clashes left alone, mirror removals off by default and moved -
#                        never deleted - when on), receive.json, status.json with counts only, and old settings files. Every file the
#                        tests touch is made up, in a temp folder (HALLOW_PHOTOS_TESTDIR).
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowPhotos.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll",
    "$fw\System.Web.Extensions.dll", "$fw\System.Xml.dll"
$common = @('/nologo', '/optimize+', "/win32icon:$src\hallow.ico", "/resource:$src\Theme.xaml,HallowPhotos.Theme.xaml", "/resource:$src\hallow.ico,HallowPhotos.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowPhotos.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\PhotosTests.exe'
    $testFiles = @(Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName)
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowPhotos.Tests.Run') + $files + $testFiles)
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    "Built $t"
}
