$asm = [Reflection.Assembly]::LoadFrom('tests/MMNextPOS.Application.Tests/bin/Release/net8.0/MMNextPOS.Application.Tests.dll')
$types = $asm.GetTypes()
$publicTypes = $types | Where-Object { $_.IsPublic -and $_.Name -like '*Tests' }
$publicTypes | ForEach-Object { $_.Name }