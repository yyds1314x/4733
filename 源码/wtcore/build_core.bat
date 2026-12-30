@echo off
rem build wtcore.dll + wttest.exe (native C++/D3D11 core)
call "C:\Program Files\Microsoft Visual Studio\18\Enterprise\VC\Auxiliary\Build\vcvars64.bat" >nul
set "SDK=C:\Program Files (x86)\Windows Kits\10"
set "INCVER=10.0.26100.0"
set "INCLUDE=%SDK%\Include\%INCVER%\um;%SDK%\Include\%INCVER%\shared;%SDK%\Include\%INCVER%\ucrt;%SDK%\Include\%INCVER%\winrt;%INCLUDE%"
set "LIB=%SDK%\Lib\%INCVER%\um\x64;%SDK%\Lib\%INCVER%\ucrt\x64;%LIB%"
cd /d "%~dp0"
cl /nologo /std:c++17 /utf-8 /O2 /EHsc /MT /W3 /D_CRT_SECURE_NO_WARNINGS /DWTCORE_EXPORTS /DUNICODE /D_UNICODE /LD wtcore_util.cpp wtcore_render.cpp /Fe:wtcore.dll /link user32.lib gdi32.lib ole32.lib windowscodecs.lib d3d11.lib dxgi.lib d3dcompiler.lib /OUT:wtcore.dll /IMPLIB:wtcore.lib
if errorlevel 1 exit /b 1
if "%1"=="core" exit /b 0
cl /nologo /std:c++17 /utf-8 /O2 /EHsc /MT /W3 /D_CRT_SECURE_NO_WARNINGS /DUNICODE /D_UNICODE wttest.cpp wtcore.lib /Fe:wttest.exe /link user32.lib ole32.lib windowscodecs.lib d3d11.lib dxgi.lib d3dcompiler.lib
if errorlevel 1 exit /b 1
echo BUILD OK