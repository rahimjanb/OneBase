"use client";

import { WorkshopSettings } from "@/components/production/workshops/WorkshopSettings";
import { useT } from "@/i18n/client";

/**
 * «Настройки → Отделы → Производство → Настройки производства»: всё, что настраивается в производстве по цехам, — в одном месте. Сейчас это
 * «Цехи» (цех, его смены, люди, подразделения Verifix и нормативы отходов); план, смены, отходы и права по цехам берут данные отсюда.
 * titled={false} — на отдельной странице, где этот заголовок уже в шапке.
 */
export function ProductionSettings({ focus, titled = true }: { focus: string | null; titled?: boolean }) {
  const t = useT();
  return (
    <div className="flex flex-col gap-3" id="production-settings">
      {titled && (
        <div className="px-1">
          <h2 className="text-lg font-semibold text-ink">{t("Настройки производства")}</h2>
          <p className="text-sm text-ink-3">{t("Цехи, смены, люди и нормативы. План, смены и отходы берут эти данные отсюда.")}</p>
        </div>
      )}
      <WorkshopSettings focus={focus} />
    </div>
  );
}
