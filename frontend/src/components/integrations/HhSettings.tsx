"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { Loader2, RefreshCw } from "lucide-react";
import { button, field, primary } from "@/components/ai/form";
import { HhAccessCard } from "@/components/recruitment/screening/HhAccessCard";
import { HhGuardCard } from "@/components/recruitment/screening/HhGuardCard";
import { Card, ErrorText, Label, useAction } from "@/components/recruitment/ui";
import { useT } from "@/i18n/client";
import { hhIntegrationPath } from "@/lib/integrations";
import { when } from "@/lib/recruitment";
import { hhApi, type HhStatus, type HhVacancyLink } from "@/lib/recruitment-flow";

/**
 * «Настройки → Интеграции → HR → HH.uz»: приложение HH (client_id, client_secret, redirect_uri, почта разработчика), вход работодателя, загрузка
 * откликов, флаг «Передавать AI резюме из API HH», «Проверить доступ HH», Quota Guard и связь вакансий HH с вакансиями OneBase (только HR с правом
 * «Подбор персонала: управление» — canLinkVacancies). redirect_uri по умолчанию — прежний /hr/recruitment/hh/callback: он уже указан в приложениях на dev.hh.ru.
 */
export function HhSettings({ canLinkVacancies }: { canLinkVacancies: boolean }) {
  const t = useT();
  const [s, setS] = useState<HhStatus | null>(null);
  const [form, setForm] = useState({ clientId: "", clientSecret: "", redirectUri: "", contactEmail: "", enabled: true, aiOnHhData: false });
  const [vacancies, setVacancies] = useState<HhVacancyLink[] | null>(null);
  const [own, setOwn] = useState<{ id: string; code: string; title: string }[]>([]);
  const [result, setResult] = useState<string | null>(null);
  const { busy, error, run } = useAction();
  const apply = (x: HhStatus) => {
    setS(x);
    setForm({ clientId: x.clientId ?? "", clientSecret: "", redirectUri: x.redirectUri ?? `${window.location.origin}/hr/recruitment/hh/callback`, contactEmail: x.contactEmail ?? "", enabled: x.enabled, aiOnHhData: x.aiOnHhData });
  };
  useEffect(() => {
    run("load", async () => apply(await hhApi.status()));
    if (canLinkVacancies) {
      import("@/lib/recruitment").then(({ recruitmentApi }) => recruitmentApi.vacancies().then((v) => setOwn(v.filter((x) => x.status !== "Closed")), () => undefined));
    }
  }, []); // eslint-disable-line react-hooks/exhaustive-deps
  if (!s) return error ? <ErrorText error={error} /> : <p className="text-sm text-ink-3">{t("Загрузка…")}</p>;

  return (
    <div className="space-y-4">
      <Card title="Подключение HH.uz">
        <p className="mb-3 text-sm text-ink-2">
          {s.connected
            ? t("Подключено: {name}. Отклики по связанным вакансиям загружаются раз в 15 минут.", { name: s.employerName ?? "—" })
            : t("Работодатель регистрирует приложение на dev.hh.ru и указывает в нём redirect_uri ниже. Список откликов на свои вакансии в API HH бесплатный; резюме через API не загружаются — просмотр расходует лимит HH.")}
        </p>
        {s.lastSyncAt && (
          <p className={`mb-3 text-sm ${s.lastSyncOk ? "text-ok" : "text-bad"}`}>
            {t("Последняя синхронизация {when}: {message}", { when: when(s.lastSyncAt), message: s.lastSyncMessage ?? "" })}
          </p>
        )}
        <div className="grid max-w-3xl gap-3 sm:grid-cols-2">
          <Label label="client_id">
            <input className={field} value={form.clientId} onChange={(e) => setForm({ ...form, clientId: e.target.value })} />
          </Label>
          <Label label="client_secret" hint={s.hasSecret ? "Сохранён; пусто — оставить прежний." : undefined}>
            <input className={field} type="password" autoComplete="off" value={form.clientSecret} onChange={(e) => setForm({ ...form, clientSecret: e.target.value })} />
          </Label>
          <Label label="redirect_uri" hint="Укажите этот адрес в настройках приложения на dev.hh.ru.">
            <input className={field} value={form.redirectUri} onChange={(e) => setForm({ ...form, redirectUri: e.target.value })} />
          </Label>
          <Label label="Почта разработчика" hint="HH требует её в заголовке запросов (HH-User-Agent).">
            <input className={field} type="email" value={form.contactEmail} onChange={(e) => setForm({ ...form, contactEmail: e.target.value })} />
          </Label>
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" className="size-4 accent-[var(--color-accent)]" checked={form.enabled} onChange={(e) => setForm({ ...form, enabled: e.target.checked })} />
            {t("Загружать отклики")}
          </label>
          <label className="flex items-start gap-2 text-sm sm:col-span-2">
            <input type="checkbox" className="mt-0.5 size-4 accent-[var(--color-accent)]" checked={form.aiOnHhData} onChange={(e) => setForm({ ...form, aiOnHhData: e.target.checked })} />
            <span>
              {t("Передавать AI резюме, полученные через API HH")}
              <span className="block text-xs text-ink-3">
                {t("По умолчанию выключено: соглашение разработчика HH (п. 4.6) запрещает передавать данные, полученные через сервис, третьим сервисам. Включайте после подтверждения юриста. Резюме, загруженные файлом, — не про это.")}
              </span>
            </span>
          </label>
          <div className="flex flex-wrap gap-2 sm:col-span-2">
            <button className={button} disabled={!!busy} onClick={() => run("save", async () => apply(await hhApi.save({ ...form, clientSecret: form.clientSecret || null })))}>
              {t("Сохранить")}
            </button>
            {s.configured && (
              <button className={primary} disabled={!!busy} onClick={() => run("connect", async () => {
                window.location.href = (await hhApi.connect()).url;
              })}>
                {s.connected ? t("Переподключить HH") : t("Подключить HH")}
              </button>
            )}
            {s.connected && (
              <>
                <button className={button} disabled={!!busy} onClick={() => run("sync", async () => {
                  setResult((await hhApi.sync()).message);
                  apply(await hhApi.status());
                })}>
                  {busy === "sync" ? <Loader2 className="size-4 animate-spin" /> : <RefreshCw className="size-4" />}
                  {t("Загрузить отклики сейчас")}
                </button>
                <button className={button} disabled={!!busy} onClick={() => run("pause", async () => apply(await hhApi.save({ ...form, clientSecret: null, enabled: !s.enabled })))}>
                  {s.enabled ? t("Остановить синхронизацию") : t("Возобновить синхронизацию")}
                </button>
                <button className={button} disabled={!!busy} onClick={() => run("disconnect", async () => apply(await hhApi.disconnect()))}>
                  {t("Отключить")}
                </button>
              </>
            )}
          </div>
        </div>
        {result && <p className="mt-2 text-sm text-ink-2">{t(result)}</p>}
        <ErrorText error={error} />
      </Card>

      {s.connected && <HhAccessCard />}

      <HhGuardCard />

      {s.connected && (
        <Card
          title="Вакансии работодателя на HH"
          actions={canLinkVacancies ? <button className={button} onClick={() => run("hhv", async () => setVacancies(await hhApi.vacancies()))}>{t("Показать")}</button> : undefined}
        >
          {!canLinkVacancies && (
            <p className="text-sm text-ink-3">{t("Связывает вакансии HH с вакансиями OneBase HR с правом «Подбор персонала: управление».")}</p>
          )}
          {vacancies && (
            <ul className="divide-y divide-line text-sm">
              {vacancies.map((v) => (
                <li key={v.hhVacancyId} className="flex flex-wrap items-center justify-between gap-2 py-2">
                  <span>
                    {v.name} {v.area && <span className="text-ink-3">· {v.area}</span>}
                  </span>
                  <select
                    className={`${field} w-72`}
                    value={v.vacancyId ?? ""}
                    onChange={(e) =>
                      run("link", async () => {
                        if (e.target.value) await hhApi.link(e.target.value, v.hhVacancyId);
                        else if (v.vacancyId) await hhApi.link(v.vacancyId, null);
                        setVacancies(await hhApi.vacancies());
                      })
                    }
                  >
                    <option value="">{t("Не связана")}</option>
                    {own.map((o) => (
                      <option key={o.id} value={o.id}>
                        {o.code} · {o.title}
                      </option>
                    ))}
                  </select>
                </li>
              ))}
            </ul>
          )}
        </Card>
      )}
    </div>
  );
}

/** Возврат с hh.ru после входа: code и state → завершение подключения, затем — к настройкам HH.uz в «Интеграциях». */
export function HhCallback() {
  const t = useT();
  const [state, setState] = useState<"busy" | "ok" | "error">("busy");
  const [message, setMessage] = useState<string | null>(null);
  useEffect(() => {
    const p = new URLSearchParams(window.location.search);
    const code = p.get("code");
    const st = p.get("state");
    if (!code || !st) {
      setState("error");
      setMessage(p.get("error_description") ?? p.get("error") ?? "HH не вернул код входа.");
      return;
    }

    hhApi.complete(code, st).then(
      (s) => {
        setState("ok");
        setMessage(s.employerName);
      },
      (e: Error) => {
        setState("error");
        setMessage(e.message);
      },
    );
  }, []);
  return (
    <Card title="HH.uz">
      {state === "busy" && <p className="text-sm text-ink-3">{t("Завершаем подключение…")}</p>}
      {state === "ok" && <p className="text-sm text-ok">{t("HH.uz подключён: {name}.", { name: message ?? "" })}</p>}
      {state === "error" && <p className="text-sm text-bad">{t(message ?? "Ошибка")}</p>}
      <Link href={hhIntegrationPath} className={`${button} mt-3`}>
        {t("К настройкам HH")}
      </Link>
    </Card>
  );
}
