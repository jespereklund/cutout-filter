$ErrorActionPreference = 'Stop'
# Brug scriptets mappe, så relative filnavne også virker fra andre mapper.
Set-Location $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
# Indlejr Main.xaml i programfilen, så brugerfladen følger med, når Cutout.exe flyttes.
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:Cutout.exe /resource:Main.xaml,Main.xaml "/r:$fx\WPF\PresentationCore.dll" "/r:$fx\WPF\WindowsBase.dll" "/r:$fx\WPF\PresentationFramework.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll App.cs Filter.cs
exit $LASTEXITCODE

