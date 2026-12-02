#!/usr/bin/env bash
# Тестовая система OneBase для показа клиентам (test.1base.uz): отдельный комплект контейнеров «onebase-preview».
# Запуск из любого места: bash deploy/preview/preview.sh <команда>
#
#   setup   — создать deploy/preview/.env: свои случайные пароли, демо-вход, домен и токен своего туннеля Cloudflare
#   up      — запустить (или перезапустить на новых образах) и дождаться ответа
#   status  — состояние контейнеров
#   logs    — журнал API (или: logs web, logs nginx …)
#   stop    — остановить; база и файлы тестовой системы остаются
#
# Рабочий OneBase (проект «onebase», корневой .env) этот скрипт не читает и не трогает. Тома не удаляет никогда.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
env_file="$here/.env"
compose=(docker compose -f "$here/docker-compose.yml" --env-file "$env_file")

need_env() {
  [[ -f "$env_file" ]] || { echo "Нет $env_file — сначала: bash deploy/preview/preview.sh setup" >&2; exit 1; }
}

env_value() { grep -E "^$1=" "$env_file" | tail -1 | cut -d= -f2-; }

cmd_setup() {
  if [[ -e "$env_file" ]]; then
    echo "Файл $env_file уже есть — не перезаписываю. Удалите его вручную, если действительно нужен новый." >&2
    exit 1
  fi
  command -v openssl >/dev/null || { echo "Нужен openssl: sudo apt install -y openssl" >&2; exit 1; }
  secret() { openssl rand -hex "$1"; }

  read -rp "Домен тестовой системы [test.1base.uz]: " public_host
  public_host="${public_host:-test.1base.uz}"
  public_host="${public_host#https://}"; public_host="${public_host#http://}"; public_host="${public_host%%/*}"

  read -rp "Демо-логин для клиентов [demo]: " login
  login="${login:-demo}"
  read -rp "Демо-пароль (его увидят на странице входа) [demo]: " password
  password="${password:-demo}"

  read -rsp "Токен ОТДЕЛЬНОГО туннеля Cloudflare для тестовой системы (Enter — без туннеля, только проверка на сервере): " tunnel_token
  echo

  umask 077
  cat > "$env_file" <<EOF
# Создано deploy/preview/preview.sh setup $(date +%F). Тестовая система — свои пароли, с рабочим .env ничего общего. Не коммитить.
COMPOSE_PROFILES=$([[ -n "$tunnel_token" ]] && echo tunnel)

PUBLIC_HOST=${public_host}

POSTGRES_DB=onebase
POSTGRES_USER=onebase
POSTGRES_PASSWORD=$(secret 24)

REDIS_PASSWORD=$(secret 24)

MINIO_ROOT_USER=onebase
MINIO_ROOT_PASSWORD=$(secret 24)
MINIO_BUCKET=onebase-files

JWT_ISSUER=onebase-preview
JWT_AUDIENCE=onebase-preview
JWT_SIGNING_KEY=$(secret 48)

# Общий демо-вход: показывается на странице входа тестовой системы.
PREVIEW_LOGIN=${login}
PREVIEW_PASSWORD=${password}

CLOUDFLARE_TUNNEL_TOKEN=${tunnel_token}
EOF
  chmod 600 "$env_file"
  echo "Готово: $env_file создан (доступ только владельцу). Дальше: bash deploy/preview/preview.sh up"
}

cmd_up() {
  need_env
  local api_image web_image
  api_image="$(env_value PREVIEW_API_IMAGE)"; api_image="${api_image:-onebase-api}"
  web_image="$(env_value PREVIEW_WEB_IMAGE)"; web_image="${web_image:-onebase-web}"
  for image in "$api_image" "$web_image"; do
    docker image inspect "$image" >/dev/null 2>&1 || {
      echo "Нет образа $image — его собирает рабочий OneBase: bash deploy/update.sh (или docker compose build api web в корне)." >&2
      exit 1
    }
  done

  "${compose[@]}" up -d
  local bind
  bind="$(env_value PREVIEW_NGINX_BIND)"; bind="${bind:-127.0.0.1:8091}"
  echo "Жду, пока тестовая система поднимется (миграции базы применяются при старте)…"
  for _ in $(seq 1 60); do
    if curl -fs "http://$bind/health" >/dev/null; then
      echo "Тестовая система работает: http://$bind (снаружи — https://$(env_value PUBLIC_HOST))"
      "${compose[@]}" ps --format 'table {{.Service}}\t{{.Status}}'
      return 0
    fi
    sleep 3
  done
  echo "Тестовая система не ответила за 3 минуты. Журнал: bash deploy/preview/preview.sh logs" >&2
  exit 1
}

case "${1:-}" in
  setup) cmd_setup ;;
  up) cmd_up ;;
  status) need_env; "${compose[@]}" ps ;;
  logs) need_env; "${compose[@]}" logs --tail 200 "${2:-api}" ;;
  stop) need_env; "${compose[@]}" stop ;;
  *)
    sed -n '2,11p' "$0" | sed 's/^# \{0,1\}//'
    exit 1
    ;;
esac
