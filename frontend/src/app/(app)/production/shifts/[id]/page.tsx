import { notFound } from "next/navigation";
import { requireShifts } from "@/components/production/guard";
import { ShiftView } from "@/components/production/ShiftView";
import { getT } from "@/i18n/server";
import type { ShiftDetail, ShiftForm } from "@/lib/production";
import type { ShiftEvaporation } from "@/lib/production-evaporation";
import { apiGetOrNull, apiTry } from "@/lib/server-api";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Смена · OneBase") };
}

/** Сменный отчёт: ввод оператора с автосохранением, закрытие, утверждение, корректировка, расчёт по результатам; испарение и его подтверждение; у открытой с составом — состав, явка, простои, сводка. */
export default async function ShiftPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const path = `/production/shifts/${id}`;
  await requireShifts();
  const shift = await apiGetOrNull<ShiftDetail>(`/api/production/shifts/${id}`, path);
  if (!shift) notFound();
  const [form, evaporation] = await Promise.all([
    shift.can.edit && !shift.ops ? apiTry<ShiftForm>("/api/production/shifts/form") : null,
    apiTry<ShiftEvaporation>(`/api/production/shifts/${id}/evaporation`),
  ]);
  return <ShiftView shift={shift} people={form?.people ?? []} evaporation={evaporation} />;
}
