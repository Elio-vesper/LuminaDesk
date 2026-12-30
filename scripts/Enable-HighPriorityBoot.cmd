@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install-elevated-boot.ps1" -ExePath "%~dp0LuminaDesk.exe"
