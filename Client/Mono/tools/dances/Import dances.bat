@echo off
rem Imports the dances of the .unitypackage files in "packages" (or of those dropped on this file) into MONO.
setlocal
set "HERE=%~dp0"
set "PY=%HERE%.venv\Scripts\python.exe"
if not exist "%PY%" (
  echo Getting ready, only the first time...
  py -3 -m venv "%HERE%.venv" || python -m venv "%HERE%.venv" || goto :no
)
"%PY%" -c "import UnityPy, numpy" 2>nul || "%PY%" -m pip install -q --disable-pip-version-check UnityPy numpy || goto :no
"%PY%" -B "%HERE%import_dances.py" %*
echo.
if not defined NOPAUSE pause
exit /b 0
:no
echo Python 3 is needed, from python.org.
if not defined NOPAUSE pause
exit /b 1
