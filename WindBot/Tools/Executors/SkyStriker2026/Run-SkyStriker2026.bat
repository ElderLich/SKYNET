@echo off
setlocal
if defined MDPRO4_ROOT set "SKYSTRIKER_LIVE_EXPANSIONS=1"
"%~dp0..\..\Run-Executor.bat" SkyStriker2026 Universal_3.EN %*
