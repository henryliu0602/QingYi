@echo off
setlocal
chcp 65001 >nul
title QingYi
where.exe node.exe >nul 2>nul
if errorlevel 1 (
 echo This optional tool requires Node.js 18 or later. Please use the download button in the extension instead.
 pause
 exit /b 1
)
node.exe "%~dp0QingYi\pack-helper.cjs"
pause