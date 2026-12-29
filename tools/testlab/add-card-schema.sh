#!/usr/bin/env bash
# Adds the card attributes of "Find card owner" to the schema of the Samba lab (docs/dev/phase3-card-lookup.md,
# unit 1): the auxiliary class admngTestCardHolder with admngTestCsnText (Unicode String) and admngTestCsnPrintable
# (Printable String), attached to the class user (card-schema.ldf). CardOwnerLookupLabTests need it.
#
# Test lab only - NEVER on a real domain: a schema change cannot be undone. Run it as root on the lab DC set up by
# setup-samba-dc.sh (samba-tool writes the DC's own database). Idempotent: a lab that already has the class attached
# to user is only checked. The change alters user for good, so CI runs it in a job of its own on a fresh lab
# (.github/workflows/ci.yml, card-lookup-lab). Samba reindexes its whole database on a schema change: seconds on a
# fresh lab, many minutes on one that weeks of test runs have filled with deleted objects (set that one up again first).
# The running samba serves the new schema without a restart; the script checks that and restarts it only as a fallback.
#
# Environment variables (all optional):
#   LAB_REALM        default CONTOSO.TEST
#   LAB_ADMIN_PASS   default P@ssw0rd!2026
#   LAB_SCHEMA_WAIT  default 180   seconds to wait for the running DC to serve the new schema before restarting it
set -euo pipefail

REALM="${LAB_REALM:-CONTOSO.TEST}"
ADMIN_PASS="${LAB_ADMIN_PASS:-P@ssw0rd!2026}"
WAIT="${LAB_SCHEMA_WAIT:-180}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
LDF="card-schema.ldf"
CLASS="admngTestCardHolder"
ATTRIBUTES=(admngTestCsnText admngTestCsnPrintable)

dns_domain="$(echo "$REALM" | tr '[:upper:]' '[:lower:]')"
base_dn="DC=${dns_domain//./,DC=}"
schema_dn="CN=Schema,CN=Configuration,$base_dn"
admin_upn="Administrator@${dns_domain}"

if [ "$(id -u)" != "0" ]; then
  echo "Run as root on the lab DC (samba-tool writes the DC's database): sudo $0" >&2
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

# What the database holds: the class, the attributes, the class in user's auxiliaryClass.
stored_count() {
  local count=0
  for name in "$CLASS" "${ATTRIBUTES[@]}"; do
    if ldap -b "$schema_dn" "(lDAPDisplayName=$name)" dn | grep -q '^dn:'; then
      count=$((count + 1))
    fi
  done
  if ldap -b "CN=User,$schema_dn" -s base auxiliaryClass | grep -qx "auxiliaryClass: $CLASS"; then
    count=$((count + 1))
  fi
  echo "$count"
}

# What the running DC serves: an existing user may hold the attributes (allowedAttributes is computed from the schema
# the LDAP server has loaded). Samba's LDAP server runs in several worker processes, each with its own copy of the
# schema, so the check needs every one of several fresh connections to pass.
served() {
  local user="CN=Administrator,CN=Users,$base_dn"
  for _ in $(seq 1 12); do
    local allowed
    allowed="$(ldap -b "$user" -s base allowedAttributes 2>/dev/null)" || return 1
    for name in "${ATTRIBUTES[@]}"; do
      grep -qx "allowedAttributes: $name" <<<"$allowed" || return 1
    done
  done
  return 0
}

expected=$((1 + ${#ATTRIBUTES[@]} + 1))
stored="$(stored_count)"
if [ "$stored" = "0" ]; then
  echo "Adding $CLASS (${ATTRIBUTES[*]}) to the schema of $dns_domain, attached to user..."
  "$samba_python" /usr/bin/samba-tool domain schemaupgrade --ldf-file="$LDF" --base-dir="$HERE"
elif [ "$stored" != "$expected" ]; then
  echo "The schema of $dns_domain has only part of card-schema.ldf ($stored of $expected parts): fix it by hand or set the lab up again." >&2
  exit 1
else
  echo "The schema of $dns_domain already has $CLASS attached to user."
fi

if [ "$(stored_count)" != "$expected" ]; then
  echo "card-schema.ldf was not applied completely." >&2
  exit 1
fi

started=$SECONDS
until served; do
  if [ $((SECONDS - started)) -ge "$WAIT" ]; then
    echo "The running DC did not serve the new schema within ${WAIT} s - restarting samba."
    kill $(pgrep -x samba) 2>/dev/null || true
    for _ in $(seq 1 30); do
      pgrep -x samba >/dev/null || break
      sleep 1
    done
    samba -D
    for _ in $(seq 1 60); do
      if ldap -b "$base_dn" -s base dn >/dev/null 2>&1; then
        break
      fi
      sleep 1
    done
    served || { echo "The DC does not serve the new schema even after a restart." >&2; exit 1; }
    break
  fi
  sleep 5
done
echo "The running DC serves $CLASS after $((SECONDS - started)) s: user accounts may hold ${ATTRIBUTES[*]}."
