#!/usr/bin/env bash
# Разовая настройка сервера портала DEG (Ubuntu 24.04).
# Запуск с Мака:
#   ssh -i <ключ> ubuntu@<IP> 'sudo bash -s' < deploy/server-setup.sh "<открытый ключ выкладки>"
# Скрипт можно запускать повторно — он ничего не ломает.
set -euo pipefail

DEPLOY_PUBKEY="${1:-}"
APP_DIR=/opt/deg-portal
DOMAIN_DEFAULT=portal.digitalexgroup.kz

if [[ -z "$DEPLOY_PUBKEY" ]]; then
  echo "ОШИБКА: передайте открытый ключ выкладки (deploy_key.pub) первым аргументом" >&2
  exit 1
fi

log() { echo -e "\n=== $* ==="; }

log "1/7 Обновление системы"
export DEBIAN_FRONTEND=noninteractive
apt-get update -q
apt-get -y -q -o Dpkg::Options::=--force-confold upgrade
apt-get -y -q install ca-certificates curl gnupg ufw unattended-upgrades fail2ban

log "2/7 Swap 2 ГБ (запасная память для сервера с 1 ГБ)"
if ! swapon --show | grep -q /swapfile; then
  fallocate -l 2G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  grep -q '^/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi
sysctl -w vm.swappiness=10 >/dev/null
echo 'vm.swappiness=10' > /etc/sysctl.d/99-deg-swap.conf

log "3/7 Docker"
if ! command -v docker >/dev/null; then
  install -m 0755 -d /etc/apt/keyrings
  curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
  chmod a+r /etc/apt/keyrings/docker.asc
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "$VERSION_CODENAME") stable" \
    > /etc/apt/sources.list.d/docker.list
  apt-get update -q
  apt-get -y -q install docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
fi
# Ограничиваем размер логов контейнеров, чтобы не забили диск
cat > /etc/docker/daemon.json <<'JSON'
{
  "log-driver": "json-file",
  "log-opts": { "max-size": "10m", "max-file": "3" }
}
JSON
systemctl enable --now docker
systemctl restart docker

log "4/7 Пользователь deploy (для автоматической выкладки из GitHub)"
if ! id deploy >/dev/null 2>&1; then
  useradd -m -s /bin/bash deploy
fi
usermod -aG docker deploy
install -d -m 700 -o deploy -g deploy /home/deploy/.ssh
echo "$DEPLOY_PUBKEY" > /home/deploy/.ssh/authorized_keys
chown deploy:deploy /home/deploy/.ssh/authorized_keys
chmod 600 /home/deploy/.ssh/authorized_keys

log "5/7 Папка приложения и секреты"
install -d -m 750 -o deploy -g deploy "$APP_DIR" "$APP_DIR/backups"
if [[ ! -f "$APP_DIR/.env" ]]; then
  cat > "$APP_DIR/.env" <<ENV
DOMAIN=$DOMAIN_DEFAULT
ACME_EMAIL=admin@digitalexgroup.kz
POSTGRES_PASSWORD=$(openssl rand -hex 24)
APP_VERSION=latest
ENV
  chown deploy:deploy "$APP_DIR/.env"
  chmod 600 "$APP_DIR/.env"
  echo "Создан $APP_DIR/.env (пароль базы сгенерирован случайно)"
else
  echo "$APP_DIR/.env уже есть — не трогаю"
fi

log "6/7 Файрвол и защита SSH"
ufw default deny incoming
ufw default allow outgoing
ufw allow OpenSSH
ufw allow 80/tcp
ufw allow 443/tcp
ufw allow 443/udp
ufw --force enable
# Вход только по ключу, root по SSH запрещён
cat > /etc/ssh/sshd_config.d/99-deg-hardening.conf <<'SSHD'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
SSHD
# Убираем облачные настройки, которые могут снова разрешить пароль
for f in /etc/ssh/sshd_config.d/*.conf; do
  [[ "$f" == */99-deg-hardening.conf ]] && continue
  sed -i 's/^\s*PasswordAuthentication\s\+yes/# &/' "$f" || true
done
sshd -t && systemctl reload ssh
systemctl enable --now fail2ban

log "7/7 Автообновления безопасности"
dpkg-reconfigure -f noninteractive unattended-upgrades

log "Готово"
docker --version
docker compose version
free -h
echo "Сервер готов к выкладке."
