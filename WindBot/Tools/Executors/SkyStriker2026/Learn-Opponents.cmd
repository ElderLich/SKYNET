@echo off
setlocal
if not defined MDPRO4_ROOT set "MDPRO4_ROOT=D:\Games\MDPro4"
pushd "%~dp0..\..\..\.." || exit /b 1
python -B -u "WindBot\Tools\Executors\SkyStriker2026\sky2026_opponents.py" --game "%MDPRO4_ROOT%" --db "DeckWorkshop\Data\standard\cards.cdb" --out "Artifacts\kb-albaz-elfnote\ygotac" %*
set "result=%ERRORLEVEL%"
if "%result%"=="0" echo Candidate and report in %CD%\Artifacts\kb-albaz-elfnote\ygotac
popd
exit /b %result%
