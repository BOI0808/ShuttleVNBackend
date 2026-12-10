@echo off
setlocal

echo Applying application migrations...

dotnet ef database update ^
    --project ".\ShuttleVNBackend.Infrastructure" ^
    --startup-project ".\ShuttleVNBackend.Api" ^
    --context ShuttleVnDbContext

if errorlevel 1 (
    echo.
    echo Applying application migrations failed.
    pause
    exit /b 1
)

echo.
echo Applying data protection key ring migrations...

dotnet ef database update ^
    --project ".\ShuttleVNBackend.Infrastructure" ^
    --startup-project ".\ShuttleVNBackend.Api" ^
    --context DataProtectionDbContext

if errorlevel 1 (
    echo.
    echo Applying data protection migrations failed.
    pause
    exit /b 1
)

echo.
echo Applying migrations successfully.
pause