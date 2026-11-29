#Requires -Version 7
# 构建 Next.js standalone 产物并装配成可打包目录
# 用法 pwsh prepare.ps1 -Configuration Release
# 产物目录固定为 bin/<Configuration>，pack-sample-plugins.ps1 按该路径取件
[CmdletBinding()]
param(
    # 生成配置，决定产物目录名
    [string]$Configuration = 'Release',

    # 跳过 npm ci，复用已有依赖
    [switch]$SkipInstall,

    # 跳过 next build，复用已有构建产物
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$staging = Join-Path $root 'bin' $Configuration
$standalone = Join-Path $root '.next' 'standalone'

Push-Location $root
try {
    if (-not $SkipInstall) {
        npm ci --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { throw 'npm ci failed' }
    }

    if (-not $SkipBuild) {
        npm run build
        if ($LASTEXITCODE -ne 0) { throw 'next build failed' }
    }
}
finally {
    Pop-Location
}

if (-not (Test-Path -LiteralPath (Join-Path $standalone 'server.js'))) {
    throw ('Next standalone output is missing at ' + $standalone + '; run without -SkipBuild first')
}

Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $staging | Out-Null
Copy-Item -Path (Join-Path $standalone '*') -Destination $staging -Recurse -Force

New-Item -ItemType Directory -Force -Path (Join-Path $staging '.next' 'static') | Out-Null
Copy-Item -Path (Join-Path $root '.next' 'static' '*') -Destination (Join-Path $staging '.next' 'static') -Recurse -Force

$public = Join-Path $root 'public'
if (Test-Path -LiteralPath $public) {
    Copy-Item -LiteralPath $public -Destination $staging -Recurse -Force
}

Copy-Item -LiteralPath (Join-Path $root 'furion-plugin.json') -Destination $staging -Force

Write-Output ('PREPARE_OK ' + $staging)
