@echo off
setlocal
set PROMPT_TEXT="Please analyze the repository configuration and source code."
if not "%~1" == "" (
    set PROMPT_TEXT="%~1"
)
echo Bundling files and copying to clipboard...
chcp 65001 > nul
npx -y @steipete/oracle --render --copy -p %PROMPT_TEXT% --file "README.md" --file "src/**" --file "tests/**"
if %ERRORLEVEL% equ 0 (
    echo [SUCCESS] Copied to clipboard! You can paste it into ChatGPT now.
) else (
    echo [ERROR] Oracle execution failed.
)
pause
