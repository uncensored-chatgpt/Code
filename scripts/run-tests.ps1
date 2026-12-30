# Runs the agent regression tests against the real models and prints PASS / FAIL per scenario.
#   powershell -ExecutionPolicy Bypass -File .\scripts\run-tests.ps1                  everything, on the model selected in the app
#   powershell -ExecutionPolicy Bypass -File .\scripts\run-tests.ps1 "" all           everything, on both of our models
#   powershell -ExecutionPolicy Bypass -File .\scripts\run-tests.ps1 edit             only scenarios with "edit" in the name
#   powershell -ExecutionPolicy Bypass -File .\scripts\run-tests.ps1 "" cdn-gemma4-uncensored   one endpoint
# The exit code is the number of failures. The last result is saved to tests\last-run.txt.
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "use-dotnet.ps1")
dotnet run --project (Join-Path $root "tests\AgentTests\AgentTests.csproj") -c Release -- @args
exit $LASTEXITCODE
