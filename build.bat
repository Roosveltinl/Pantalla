@echo off
SET PROJECT_NAME=pantalla
SET EXE_PATH=bin\Debug\%PROJECT_NAME%.exe

echo ===============================================
echo Building WPF .NET 3.5 Application...
echo ===============================================

set MSBUILD_PATH=%windir%\Microsoft.NET\Framework\v3.5\MSBuild.exe

REM Check if MSBuild for .NET 3.5 exists
if not exist "%MSBUILD_PATH%" (
    echo.
    echo ERROR: MSBuild for .NET Framework 3.5 not found.
    echo Please ensure '.NET Framework 3.5' is enabled in 'Turn Windows features on or off'.
    echo.
    pause
    exit /b 1
)

REM Run the build command
"%MSBUILD_PATH%" "%PROJECT_NAME%.csproj" /t:Rebuild /p:Configuration=Debug

if %errorlevel% neq 0 (
    echo.
    echo BUILD FAILED. Please check the errors above.
    echo.
    pause
    exit /b 1
) else (
    echo.
    echo BUILD SUCCEEDED!
    echo Executable created at: %EXE_PATH%
    echo.
)

REM ===============================================
REM RUN THE APPLICATION (Added Command)
REM ===============================================

echo ===============================================
echo Running Application...
echo ===============================================

REM Use 'START' to launch the Windows Executable (.exe) and detach it
REM from the current command prompt window.
START "" "%EXE_PATH%"

echo Application launched.
pause