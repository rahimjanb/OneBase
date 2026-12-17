import { notFound } from "next/navigation";
import { requireOrder } from "@/components/production/guard";
import { OrderDetailView } from "@/components/production/OrderDetailView";
import { getT } from "@/i18n/server";
import type { ProductionOrderDetail } from "@/lib/production";
import type { OrderSubstitutionsView } from "@/lib/production-alternatives";
import type { OrderOutputCheck } from "@/lib/production-quality";
import { apiGetOrNull, apiTry } from "@/lib/server-api";

export async function generateMetadata() {
  const t = await getT();
  return { title: t("Задание на выпуск · OneBase") };
}

/** Карточка задания на выпуск (мастеру цеха — своё задание): потребность, проверка готовой продукции, замена сырья альтернативой, выдачи и возвраты по партиям, сверка нормы после закрытия. */
export default async function OrderPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const path = `/production/orders/${id}`;
  const nav = await requireOrder(path);
  const order = await apiGetOrNull<ProductionOrderDetail>(`/api/production/orders/${id}`, path);
  if (!order) notFound();
  const [substitutions, outputCheck] = await Promise.all([
    apiTry<OrderSubstitutionsView>(`/api/production/orders/${id}/substitutions`),
    apiTry<OrderOutputCheck>(`/api/production/orders/${id}/output-check`),
  ]);
  return <OrderDetailView order={order} substitutions={substitutions} outputCheck={outputCheck} recipes={nav.sees} />;
}
