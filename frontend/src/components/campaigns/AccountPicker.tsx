"use client";

import { useT } from "@/i18n/client";
import { makePrimary, toggleAccount, type AccountChoice, type CampaignAccount } from "@/lib/campaigns";

/**
 * Аккаунты рассылки галочками: каждый отмеченный отправляет всем получателям со своего номера. Основной — из его чатов выбираются
 * получатели, через него тест; дополнительные отправляют тем же чатам, если видят их. Минимум один аккаунт.
 */
export function AccountPicker({
  accounts,
  value,
  onChange,
  disabled,
}: {
  accounts: CampaignAccount[];
  value: AccountChoice;
  onChange: (next: AccountChoice) => void;
  disabled?: boolean;
}) {
  const t = useT();
  const several = value.extras.length > 0;
  return (
    <div>
      <div role="group" aria-label={t("Аккаунты Telegram")} className="flex flex-wrap gap-2">
        {accounts.map((a) => {
          const isPrimary = a.id === value.primary;
          const on = isPrimary || value.extras.includes(a.id);
          const only = isPrimary && !several;
          return (
            <div
              key={a.id}
              className={`flex flex-wrap items-center gap-x-2 gap-y-1 rounded-lg border px-2.5 py-1.5 text-sm ${on ? "border-accent/50 bg-accent-soft/40" : "border-line"}`}
            >
              <label className={`flex items-center gap-2 ${only || disabled ? "" : "cursor-pointer"}`} title={only ? t("Нужен хотя бы один аккаунт") : undefined}>
                <input
                  type="checkbox"
                  checked={on}
                  disabled={disabled || only}
                  onChange={() => onChange(toggleAccount(value, a.id))}
                  className="size-4 accent-[var(--color-accent)]"
                />
                <span className="text-ink">
                  {a.name}
                  {a.username ? ` (@${a.username})` : ""}
                </span>
              </label>
              <span className={`text-xs ${a.status === "Connected" ? "text-ok" : "text-warn"}`}>{a.status === "Connected" ? t("подключён") : t("не подключён")}</span>
              {isPrimary && several && (
                <span
                  className="rounded-full bg-accent-soft px-2 py-0.5 text-xs font-medium text-accent-strong"
                  title={t("Из чатов основного аккаунта выбираются получатели; через него — тест")}
                >
                  {t("основной")}
                </span>
              )}
              {on && !isPrimary && (
                <button
                  type="button"
                  className="text-xs text-accent-strong hover:underline disabled:opacity-50"
                  disabled={disabled}
                  onClick={() => onChange(makePrimary(value, a.id))}
                >
                  {t("сделать основным")}
                </button>
              )}
            </div>
          );
        })}
      </div>
      {accounts.length > 1 && (
        <p className="mt-1.5 text-xs text-ink-3">
          {several
            ? t("Каждый отмеченный аккаунт отправит сообщение всем получателям — со своего номера. Получатели выбираются из чатов основного аккаунта; если дополнительный аккаунт не видит чат, с него туда не уйдёт.")
            : t("Отметьте второй аккаунт, чтобы получатели получили сообщение с обоих номеров.")}
        </p>
      )}
    </div>
  );
}
