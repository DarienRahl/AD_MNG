#!/usr/bin/env bash
# Adds AD-integrated DNS to the Samba lab (Track N, docs/dev/n-dns-dhcp.md): the application partitions DomainDnsZones
# and ForestDnsZones with the zones of the lab domain (contoso.test, _msdcs.contoso.test) and the root hints.
# DnsZoneLabTests need them. setup-samba-dc.sh provisions with --dns-backend=NONE, so the lab has no DNS partitions of its
# own. The DC still answers no DNS queries (smb.conf keeps no "dns" in "server services"): Sternik AD reads the zones over
# LDAP, and samba-tool dns (RPC) works without that service.
#
# Test lab only - NEVER on a real domain: it writes into the DC's database. Run it as root on the lab DC set up by
# setup-samba-dc.sh. Idempotent: a lab that already has the zones is only checked. It stops samba for the upgrade
# (samba_upgradedns writes the database directly) and starts it again.
#
# Environment variables (all optional):
#   LAB_REALM        default CONTOSO.TEST
#   LAB_ADMIN_PASS   default P@ssw0rd!2026
#   LAB_DNS_IPV4     default: the first IPv4 address of "hostname -I" that is not 127.x - the address of the DC's A records
#   LAB_SMB_CONF     default /etc/samba/smb.conf
set -euo pipefail

REALM="${LAB_REALM:-CONTOSO.TEST}"
ADMIN_PASS="${LAB_ADMIN_PASS:-P@ssw0rd!2026}"
SMB_CONF="${LAB_SMB_CONF:-/etc/samba/smb.conf}"

dns_domain="$(echo "$REALM" | tr '[:upper:]' '[:lower:]')"
base_dn="DC=${dns_domain//./,DC=}"
admin_upn="Administrator@${dns_domain}"
domain_container="CN=MicrosoftDNS,DC=DomainDnsZones,$base_dn"
forest_container="CN=MicrosoftDNS,DC=ForestDnsZones,$base_dn"

if [ "$(id -u)" != "0" ]; then
  echo "Run as root on the lab DC (samba_upgradedns writes the DC's database): sudo $0" >&2
  exit 1
fi

# The interpreter that ships the samba modules (as setup-samba-dc.sh).
samba_python=/usr/bin/python3
for candidate in /usr/bin/python3.12 /usr/bin/python3; do
  if [ -x "$candidate" ] && "$candidate" -c 'import samba' 2>/dev/null; then
    samba_python="$candidate"
    break
  fi
done

ldap() { ldapsearch -x -LLL -o ldif-wrap=no -H ldap://127.0.0.1 -D "$admin_upn" -w "$ADMIN_PASS" "$@"; }

wait_for_ldap() {
  for _ in $(seq 1 60); do
    if ldap -b "$base_dn" -s base dn >/dev/null 2>&1; then
      return 0
    fi
    sleep 1
  done
  echo "The DC does not answer LDAP." >&2
  return 1
}

# 1 when the zone is there, 0 when not (also when the partition does not exist).
has_zone() { ldap -b "$2" -s one "(&(objectClass=dnsZone)(name=$1))" dn 2>/dev/null | grep -c '^dn:' || true; }

zones_present() { echo "$(($(has_zone "$dns_domain" "$domain_container") + $(has_zone "_msdcs.$dns_domain" "$forest_container")))"; }

if ! pgrep -x samba >/dev/null; then
  samba -D -s "$SMB_CONF"
fi
wait_for_ldap

present="$(zones_present)"
if [ "$present" = "2" ]; then
  echo "The lab already has the DNS zones of $dns_domain."
  exit 0
fi

if ldap -b "CN=Partitions,CN=Configuration,$base_dn" "(nCName=DC=DomainDnsZones,$base_dn)" dn | grep -q '^dn:'; then
  echo "The lab has DNS partitions but not the zones of $dns_domain: set it up again (setup-samba-dc.sh)." >&2
  exit 1
fi

ipv4="${LAB_DNS_IPV4:-$(hostname -I | tr ' ' '\n' | grep -E '^[0-9]+(\.[0-9]+){3}$' | grep -v '^127\.' | head -n 1 || true)}"
if [ -z "$ipv4" ]; then
  echo "No IPv4 address other than 127.x found: set LAB_DNS_IPV4." >&2
  exit 1
fi

echo "Creating the DNS partitions and zones of $dns_domain (DC address $ipv4)..."
kill $(pgrep -x samba) 2>/dev/null || true
for _ in $(seq 1 30); do
  pgrep -x samba >/dev/null || break
  sleep 1
done

# samba_upgradedns already needs CN=DnsAdmins to read the provision, which --dns-backend=NONE does not create: add the
# DNS accounts first.
"$samba_python" -I - "$SMB_CONF" <<'PY'
import sys
import ldb
from samba.auth import system_session
from samba.param import LoadParm
from samba.provision.sambadns import add_dns_accounts
from samba.samdb import SamDB

lp = LoadParm()
lp.load(sys.argv[1])
samdb = SamDB(url=lp.private_path("sam.ldb"), session_info=system_session(), lp=lp)
domain = str(samdb.domain_dn())
if not samdb.search(base=domain, scope=ldb.SCOPE_SUBTREE, expression="(sAMAccountName=DnsAdmins)", attrs=[]):
    add_dns_accounts(samdb, domain)
PY

# "interfaces" is overridden for this run only: the lab's smb.conf binds to lo, and the DC's A records need an address.
upgrade_log="$(mktemp)"
if ! "$samba_python" /usr/sbin/samba_upgradedns --configfile="$SMB_CONF" --dns-backend=SAMBA_INTERNAL \
    --option="interfaces=$ipv4 lo" >"$upgrade_log" 2>&1; then
  cat "$upgrade_log" >&2
  rm -f "$upgrade_log"
  samba -D -s "$SMB_CONF"
  exit 1
fi
rm -f "$upgrade_log"

samba -D -s "$SMB_CONF"
wait_for_ldap

if [ "$(zones_present)" != "2" ]; then
  echo "samba_upgradedns did not create the zones of $dns_domain." >&2
  exit 1
fi
echo "The lab serves the DNS zones of $dns_domain over LDAP."
