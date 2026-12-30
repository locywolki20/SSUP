@echo off
rem UPS MaxiCode Decoder - double-click to start. Opens http://127.0.0.1:5077 in your browser.
cd /d "%~dp0"
if exist "app\MaxiCodeDecoder.exe" goto run
echo First start: building the decoder (needs the .NET 8 SDK) ...
dotnet publish MaxiCodeDecoder.csproj -c Release -o app -nologo -v q
if errorlevel 1 (
  echo.
  echo Build failed. Install the .NET 8 SDK from https://dotnet.microsoft.com/download and try again.
  pause
  exit /b 1
)
:run
"app\MaxiCodeDecoder.exe" %*
