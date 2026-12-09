#!/usr/bin/env bash
# Load test on the test box (DL380 CT 160) — never against production.
#   bash run-load-test.sh BOTS MINUTES [Hadal.LoadTest options, e.g. --ramp 120 --chat]
# Needs the hadal-loadtest image (server/Hadal.LoadTest/Dockerfile, built on Doku and docker-loaded here) and, for more
# than 20 bots, HADAL_GUEST_LOGINS_PER_HOUR / HADAL_ACCOUNT_REQUESTS_PER_MINUTE raised in /opt/hadal/server/.env with the
# gateway recreated (every bot comes from one IP). Put them back afterwards. Bots delete their accounts at the end.
# Results: /root/loadtest/run-N.txt, result-N.json and stats-N.txt (docker stats every 5 s).
N=$1; M=$2; shift 2
OUT=/root/loadtest; mkdir -p $OUT
( while true; do docker stats --no-stream --format '{{.Name}} {{.CPUPerc}} {{.MemUsage}}' hadal-gateway hadal-postgres | sed "s/^/$(date +%T) /"; sleep 5; done ) > $OUT/stats-$N.txt 2>&1 &
SP=$!
docker run --rm --network host -v $OUT:/out hadal-loadtest --url http://127.0.0.1:19001 --bots $N --minutes $M --out /out/result-$N.json --cleanup "$@" > $OUT/run-$N.txt 2>&1
RC=$?
kill $SP
echo "exit $RC"; tail -22 $OUT/run-$N.txt
echo "--- gateway CPU% max/avg, mem max"
grep hadal-gateway $OUT/stats-$N.txt | awk '{gsub("%","",$3); c=$3+0; s+=c; n++; if(c>m)m=c; mem=$4} END {printf "cpu max %.0f%% avg %.0f%% (n=%d) last mem %s\n", m, s/n, n, mem}'
grep hadal-postgres $OUT/stats-$N.txt | awk '{gsub("%","",$3); c=$3+0; s+=c; n++; if(c>m)m=c; mem=$4} END {printf "pg cpu max %.0f%% avg %.0f%% last mem %s\n", m, s/n, mem}'
