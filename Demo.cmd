@echo off
setlocal
cd /d "%~dp0"
set "ASPNETCORE_ENVIRONMENT=Development"
set "DOTNET_ENVIRONMENT=Development"
set "Admin__Username=demo"
set "Admin__Password=Yurielt-Demo-44"
set "DataDirectory=%TEMP%\YurieltDemo-%RANDOM%-%RANDOM%"
mkdir "%DataDirectory%" || exit /b 1
echo Demo: http://127.0.0.1:5063/admin
dotnet run --no-launch-profile --project Yurielt.Web -p:NuGetAudit=false -- --urls=http://127.0.0.1:5063 --Telegram:Subscriptions=false --Telegram:BotToken=
