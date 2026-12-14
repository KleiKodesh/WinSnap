@echo off
rem Rebuilds the committed type libraries and winsnap.res. Needs the VS C++ tools (midl, rc).
call "C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul
cd /d %~dp0
midl /nologo /win64 /tlb winsnap64.tlb /h nul.h /iid nul_i.c winsnap.idl || exit /b 1
midl /nologo /win32 /tlb winsnap32.tlb /h nul.h /iid nul_i.c winsnap.idl || exit /b 1
del nul.h nul_i.c 2>nul
rc /nologo /fo winsnap.res winsnap.rc || exit /b 1
