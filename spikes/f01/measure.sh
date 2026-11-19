#!/usr/bin/env bash
set -u
probe=target/release/driver-probe
run() {
 echo "[$1]"
 shift
 timeout 130 "$probe" "$@"
 echo "exit=$?"
}
export TSDM_TRUST=1
for port in 15417 15422 15425; do
 run D1 "$port"
 for mode in optional mandatory strict; do
  for trust in 0 1; do
   TSDM_TLS=$mode TSDM_TRUST=$trust run "D2 $port $mode trust=$trust" "$port" "SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id=@@SPID"
  done
 done
done
run D3 15422 'SELECT * FROM TsdmSpike.dbo.Mixed'
run D4 15422 cancel
run D5 15422 "PRINT 'print'; RAISERROR('notice',10,2); EXEC('CREATE PROCEDURE #bad AS RAISERROR(''bad'',16,3)'); EXEC #bad"
run D6 15422 'CREATE TABLE #a(i int); INSERT #a VALUES(1),(2); SELECT i FROM #a; UPDATE #a SET i=3; SELECT COUNT(*) total FROM #a'
run D7 15425 'SELECT * FROM TsdmSpike.dbo.Types'
run D8 15422 'USE TsdmSpike; SELECT @@SPID,DB_NAME(),@@VERSION'
run D12 15422 'SET STATISTICS XML ON; SELECT TOP(1) id FROM TsdmSpike.dbo.Mixed'
run D12-estimated 15422 plan
TSDM_TIMEOUT=1 run D9-timeout 15422 "WAITFOR DELAY '00:01:00'"
