# 星夜猫娘自定义配置一键恢复（旧入口，转发到 install.ps1）
# 用法不变：powershell -ExecutionPolicy Bypass -File restore.ps1
#             参数与 install.ps1 完全一致（-NoProxy / -SkipCompile / -SkipPluginInstall）
& (Join-Path $PSScriptRoot 'install.ps1') @args
exit $LASTEXITCODE
