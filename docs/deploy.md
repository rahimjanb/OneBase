# Выкладка OneBase на сервер

Схема: Ubuntu + Docker, сайт открывается через **Cloudflare Tunnel** — HTTPS даёт Cloudflare, порты сервера наружу не открываются
(`cloudflared → nginx → web / api`). База переносится с рабочего компьютера дампом: пользователи, роли, настройки AI и Linko
(ключи зашифрованы, ключ шифрования лежит в той же базе), загруженные данные Linko и чаты.

Что нужно на сервере: Docker с `docker compose` (v2), `git`, `openssl`, `curl`; от 4 ГБ памяти (сборка фронтенда) и от 15 ГБ диска.

## 1. На рабочем компьютере

**Сменить пароль администратора.** Сейчас вход `1` / `1`, а база уйдёт в интернет. «Настройки → Пользователи и роли» →
«Изменить» в своей строке → «Новый пароль» (от 8 символов) → «Сохранить». Логин тоже лучше сменить на нормальный.

**Сделать дамп базы** (PowerShell):

```powershell
docker exec onebase-postgres-1 pg_dump -U onebase -d onebase -Fc -f /tmp/onebase.dump
docker cp onebase-postgres-1:/tmp/onebase.dump $HOME\onebase.dump
docker exec onebase-postgres-1 rm /tmp/onebase.dump
```

**Скопировать дамп на сервер** (подставьте пользователя и IP):

```powershell
scp $HOME\onebase.dump root@IP_СЕРВЕРА:~/
```

В дампе персональные данные и зашифрованные ключи — после выкладки удалите его и с компьютера, и с сервера.

## 2. Cloudflare Tunnel

1. Cloudflare → **Zero Trust** → **Networks → Tunnels** → **Create a tunnel** → **Cloudflared**, имя `onebase`.
2. На шаге установки скопируйте **токен** — длинную строку после `--token` в показанной команде. Саму команду запускать
   не нужно: cloudflared запустится в Docker.
3. **Public hostname**: домен (и поддомен, если нужен) → **Service**: тип `HTTP`, адрес `nginx:80` → **Save**.
4. **Sales Base** (полевые продажи): ещё один **Public hostname** `sales.1base.uz` → **Service** `HTTP`, адрес `nginx:81` → **Save**.
   Другой домен — задайте его в `.env` как `FIELD_HOST=...` (по умолчанию `sales.1base.uz`), вида `sales.<основной домен>`:
   по префиксу «sales.» его узнают service worker и ссылки в push-уведомлениях. Подробнее — [sales-base.md](sales-base.md).

## 3. На сервере

```bash
git clone https://github.com/rahimjanb/OneBase.git ~/onebase
cd ~/onebase

bash deploy/setup-env.sh                  # спросит домен и токен туннеля; пароли сгенерирует сам
bash deploy/restore-db.sh ~/onebase.dump  # только в пустую базу, до первого запуска
docker compose up -d --build              # первая сборка — 5–10 минут

curl -s http://127.0.0.1:8080/health      # ответ: Healthy
docker compose ps                         # все сервисы Up, cloudflared тоже
rm ~/onebase.dump
```

Откройте `https://ваш-домен` и войдите.

## 4. После запуска

- «Настройки → Интеграции → Linko» — «Проверить»; синхронизация идёт сама каждые 30 минут (`Sales:Sync:IntervalMinutes`, сверка — в 03:00), между запусками — кнопкой «Обновить».
- Остановите OneBase на рабочем компьютере, чтобы Linko не синхронизировался дважды.
- Google Sheets (оплаты, расходы, нормы, остатки акта сверки, план первички, дилеры регионов): на рабочем компьютере «Настройки → Источники
  данных → Экспорт настроек», на сервере — «Импорт настроек»: файл и ключ JSON сервисного аккаунта → «Проверить» → «Перенести» → у каждой
  привязки «Синхронизировать сейчас» ([data-sources.md](data-sources.md), «Перенос настроек на сервер»). Ключ в git не кладётся.
- Резервные копии: `bash deploy/onebase-backup.sh backup --keep 14` — полная зашифрованная копия (база, файлы MinIO, векторы
  Qdrant, `.env`, код) в `~/onebase-backups`; один раз перед этим — ключ восстановления, каждую ночь — строка для `crontab -e`:
  [disaster-recovery.md](disaster-recovery.md). Старый `bash deploy/backup.sh` (только дамп базы) работает как раньше.
  Копии лучше периодически забирать с сервера.

## Перенос только данных Linko

Если на сервере уже свои пользователи и настройки, а данных Linko нет (или полная синхронизация идёт слишком долго),
переносятся только схемы `linko` и `sales` — вместе с состоянием синхронизации, так что дальше Linko догружается
с того же места. Пользователи, роли, ключи AI, токены Linko и чаты сервера не трогаются.

На рабочем компьютере (PowerShell):

```powershell
docker exec onebase-postgres-1 pg_dump -U onebase -d onebase -Fc --data-only --schema=linko --schema=sales -f /tmp/onebase-linko.dump
docker cp onebase-postgres-1:/tmp/onebase-linko.dump $HOME\onebase-linko.dump
docker exec onebase-postgres-1 rm /tmp/onebase-linko.dump
scp $HOME\onebase-linko.dump root@IP_СЕРВЕРА:~/
```

На сервере:

```bash
cd ~/onebase && git pull
bash deploy/restore-linko.sh ~/onebase-linko.dump
rm ~/onebase-linko.dump
```

Скрипт останавливает API на время переноса и запускает снова. Всё одной транзакцией: при ошибке данные сервера
остаются как были. Схема `sales` заменяется целиком — вместе с планами регионов и P&L дилеров (`sales."PnlValues"`): то, что загрузили
через AI Data Manager только на сервере, заменится содержимым дампа.

## Обновление

```bash
cd ~/onebase && bash deploy/update.sh
```

Скрипт забирает новую версию из GitHub, пересобирает `api` и `web`, перезапускает и ждёт ответа `/health`.
Миграции базы применяются при старте API. Данные (тома Docker) не затрагиваются. Если изменилась конфигурация nginx
или `docker-compose.yml` (например, появился сайт Sales Base на порту 81), скрипт сам пересоздаёт контейнер nginx.

## Браузеры

Сборка фронтенда — под iOS / Safari 15.4+, Chrome, Edge и Firefox 100+ (`browserslist` в `frontend/package.json`). По умолчанию
Next.js 16 собирает только под Safari 16.4+, и на iPhone с iOS 16.0–16.3 приложение не запускалось: блоки `static {}` в общем
скрипте — синтаксическая ошибка. Проверка готовой сборки: в чанках `.next/static` нет `static {}`, RegExp с lookbehind и API новее
Safari 15.4 без проверки. На iOS 16 и старше (`@supports (-webkit-touch-callout: none) and (not (font-size-adjust: 1))` в
`globals.css`) отключено размытие фона под нижней панелью и карточками — на iPhone 8 и X оно тормозит прокрутку.
Push-уведомления на iPhone — с iOS 16.4 и только в приложении на экране «Домой».

## Если что-то не так

Sales Base на сервере без Cloudflare: `docker compose exec -T nginx wget -qO- http://127.0.0.1:81/health` — ответ `Healthy`.


| Симптом | Что смотреть |
|---|---|
| Сайт не открывается | `docker compose logs --tail 50 cloudflared` — токен туннеля, Public hostname → `nginx:80` |
| Экран «Нет соединения» с кнопкой «Повторить» | Это не ответ сервера, а офлайн-страница service worker (`frontend/public/sw.js`, `offline.html`): браузер не получил вообще никакого ответа — нет интернета, сеть сменилась, телефон после сна взял оборванное соединение, Cloudflare недоступен у провайдера. Сервер, который лежит или обновляется, даёт страницу 502/530, а не этот экран. Переход повторяется дважды (0,6 и 1,5 с), заглушка сама проверяет связь (3 с, дальше реже, до 30 с) и открывает страницу, когда сервер отвечает без 5xx. Проверка с любого компьютера: `curl -sI https://ДОМЕН/manifest.webmanifest` |
| 502 / ошибка сервера | `docker compose logs --tail 100 api` и `docker compose logs --tail 100 web` |
| «This page couldn't load», в логе web — `does not match origin` | В `.env` нет `PUBLIC_HOST=ваш-домен`; добавить и `docker compose up -d` |
| «Неверный логин или пароль» у администратора | `bash deploy/reset-admin.sh ЛОГИН` — новый пароль (вводится скрыто), вход включается, роль «Администратор»; логина нет — создаётся. Покажет и число заказов Linko: 0 — дамп не восстановлен |
| В журнале «Linko …: нет ответа за 60 с» | Скорость ответа Linko с сервера: `docker compose exec -T api dotnet OneBase.Api.dll linko-page stock_transfers 1000 200 2>&1 \| grep страница`. Если долго — уменьшить размер страницы этой сущности в `Linko:PageSizes` (appsettings.json) |
| После входа снова страница входа | Сайт открыт по http — сессия ставится только по https. nginx перенаправляет сам, если задан `PUBLIC_HOST` |
| Консультант обрывается | `docker compose logs api` — таймауты; nginx держит поток до 300 с, API шлёт «пульс» каждые 15 с |

Файл `.env` на сервере — секреты (`chmod 600`); в git он не попадает. Храните его копию в надёжном месте.
Пароль PostgreSQL из `.env` задаётся базе при первом запуске: если потом поменять его только в `.env`, API не подключится
к базе — менять нужно и в самой базе (`ALTER USER`).
