@echo off
cd /d "%~dp0"
if exist "src\data\calculadora-pro.db" (
    echo Compactando base oficial calculadora-pro.db...
    python -c "import gzip, shutil; shutil.copyfileobj(open(r'src\data\calculadora-pro.db','rb'), gzip.open(r'app_csharp\calculadora-pro.db.gz','wb',9))"
) else (
    echo Usando base oficial compactada existente em app_csharp\calculadora-pro.db.gz...
)
echo Compilando CalculadoraRTC.exe nativo (Windows x64 sem instalacao)...
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ ^
    /out:"CalculadoraRTC.exe" ^
    /win32icon:"app_csharp\app_icon.ico" ^
    /resource:"app_csharp\calculadora-pro.db.gz,calculadora-pro.db.gz" ^
    /resource:"Logo.jpeg,Logo.jpeg" ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Data.dll ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Xml.dll ^
    /r:System.Xml.Linq.dll ^
    /r:System.IO.Compression.dll ^
    /r:System.IO.Compression.FileSystem.dll ^
    /r:System.Web.Extensions.dll ^
    "app_csharp\WinsqliteInterop.cs" ^
    "app_csharp\MotorOficialRtc.cs" ^
    "app_csharp\RepositorioExportador.cs" ^
    "app_csharp\JanelaPrincipalProgram.cs"
echo Concluido!
