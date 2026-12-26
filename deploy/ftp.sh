#!/usr/bin/env bash
# يرفع فولدر publish على الاستضافة عن طريق FTPS. ما بيمسحش حاجة من السيرفر، فـ App_Data بيفضل زي ما هو.
set -euo pipefail
for v in FTP_SERVER FTP_USER FTP_PASSWORD ADMIN_PASSWORD; do
  [ -n "${!v:-}" ] || { echo "::error::Missing secret: $v"; exit 1; }
done
[ "${#ADMIN_PASSWORD}" -ge 8 ] || { echo "::error::ADMIN_PASSWORD must be 8 characters or more"; exit 1; }
DIR="${FTP_DIR:-/wwwroot}"
jq -n '{Admin:{Username:"admin",Password:env.ADMIN_PASSWORD}}' > publish/appsettings.Production.json
echo '<!doctype html><meta charset="utf-8"><p dir="rtl">البرنامج بيتحدث. جرب بعد دقيقة.</p>' > app_offline.htm

export LFTP_PASSWORD="$FTP_PASSWORD"
ftp() {
  lftp -c "set cmd:fail-exit yes; set ftp:ssl-force yes; set ftp:ssl-protect-data yes; set net:max-retries 3; set net:timeout 30;
    open --env-password -u \"$FTP_USER\" \"ftp://$FTP_SERVER\"; $1"
}
# app_offline.htm بيوقف البرنامج مؤقتًا عشان ملفاته تتبدل
trap 'ftp "cd \"$DIR\"; rm -f app_offline.htm" || echo "::warning::Delete app_offline.htm from the site by hand"' EXIT
ftp "cd \"$DIR\"; put app_offline.htm"
sleep "${WAIT:-10}"
ftp "cd \"$DIR\"; mirror -R --verbose=1 --no-perms --exclude ^App_Data/ publish ."
