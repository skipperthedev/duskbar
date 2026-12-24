# Leaves the DNS servers alone, so a DNS filter keeps working. That is why "netsh int ip reset" isn't here.
'::20 Resetting Windows sockets'
netsh.exe winsock reset
if ($LASTEXITCODE -ne 0) { throw 'Windows sockets could not be reset.' }
'::50 Clearing the address cache'
ipconfig.exe /flushdns
'::70 Asking the router for a new address'
ipconfig.exe /renew
exit 0
