@echo off
REM Part A acceptance: scripted fake feed (no live market needed).
set "ASPNETCORE_URLS=http://localhost:5000"
pushd "%~dp0"
"%~dp0SignalBot.App.exe" --SignalBot:MarketData:Source=fake %*
popd
