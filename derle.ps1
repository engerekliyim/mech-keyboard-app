# Windows sürümünü derler.
$f = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
Push-Location $PSScriptRoot
& "$f\csc.exe" /nologo /codepage:65001 /optimize /platform:x64 /target:winexe /out:TusSesi.new.exe /win32icon:simge\TusSesi.ico "/lib:$f\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll `
    "/resource:click.f32,click.f32" "/resource:simge\TusSesi.ico,icon.ico" "/resource:simge\kart.jpg,kart.jpg" *.cs
$ok = $LASTEXITCODE -eq 0
if ($ok) {
    # Program açıkken dosyası değiştirilemez; o zaman yeni sürüm TusSesi.new.exe olarak kalır.
    try { Move-Item TusSesi.new.exe TusSesi.exe -Force -ErrorAction Stop; "Hazır: TusSesi.exe" }
    catch { "Tuş Sesi açık. Kapatıp bu betiği yeniden çalıştır." }
}
Pop-Location
if (-not $ok) { exit 1 }
