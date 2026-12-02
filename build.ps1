$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('WindowsBase', 'PresentationCore', 'PresentationFramework') | ForEach-Object {
    '/reference:' + (Join-Path $framework "WPF\$_.dll")
}
Push-Location $PSScriptRoot
try {
    & (Join-Path $framework 'csc.exe') /nologo /target:winexe /optimize+ /utf8output /codepage:65001 /out:MiniPet.exe /resource:knight-actions.png,MiniPet.knight-actions.png /resource:knight-unhelmeted-actions.png,MiniPet.knight-unhelmeted-actions.png /resource:fallen-helmet.png,MiniPet.fallen-helmet.png @refs /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll MiniPet.cs Girl.cs
    if ($LASTEXITCODE -ne 0) { throw 'MiniPet build failed.' }
} finally { Pop-Location }

