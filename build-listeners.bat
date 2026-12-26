@echo off
rem Builds the two native listeners into build\listeners. The app's build copies them beside the app.
rem Needs the Visual C++ x64 tools (Visual Studio or its Build Tools, 2017 or later) and a 64-bit MAK RTI.
rem
rem   /std:c++14               the RTI headers use throw(A, B), which C++17 removed
rem   /DRTI_USES_STD_FSTREAM   without it, the 1.3 headers include the long-gone fstream.h
setlocal
if "%MAK_RTIDIR%"=="" set "MAK_RTIDIR=C:\MAK\makRti5.0.1"
set "SOURCE=%~dp0src\HlaMessageValidator.Listeners"
set "OUTPUT=%~dp0build\listeners"
set "OBJECTS=%~dp0build\obj"
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"

if not exist "%MAK_RTIDIR%\include\HLA1516E\RTI\RTI1516.h" (
    echo No MAK RTI in "%MAK_RTIDIR%". Set MAK_RTIDIR to its folder.
    exit /b 1
)

set "VSROOT="
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -all -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%i"
if "%VSROOT%"=="" (
    echo No Visual C++ x64 tools found. Add "Desktop development with C++" in the Visual Studio Installer.
    exit /b 1
)
call "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>&1 || exit /b 1

if not exist "%OUTPUT%" mkdir "%OUTPUT%"
if not exist "%OBJECTS%" mkdir "%OBJECTS%"
set "OPTIONS=/nologo /EHsc /MD /O2 /W3 /wd4290 /wd4251 /utf-8 /std:c++14 /DNOMINMAX /DRTI_USES_STD_FSTREAM /D_CRT_SECURE_NO_WARNINGS"

cl %OPTIONS% /I "%MAK_RTIDIR%\include\HLA13" /Fo"%OBJECTS%\\" /Fe"%OUTPUT%\listener-hla13.exe" "%SOURCE%\listener_hla13.cpp" /link /LIBPATH:"%MAK_RTIDIR%\lib" libRTI-NG_64.lib libfedtime_64.lib || exit /b 1
cl %OPTIONS% /I "%MAK_RTIDIR%\include\HLA1516E" /Fo"%OBJECTS%\\" /Fe"%OUTPUT%\listener-evolved.exe" "%SOURCE%\listener_evolved.cpp" /link /LIBPATH:"%MAK_RTIDIR%\lib" librti1516e64.lib libfedtime1516e64.lib || exit /b 1

echo Built "%OUTPUT%"
