"use client";

import "leaflet/dist/leaflet.css";
import { useEffect, useMemo, useRef, useState } from "react";
import type * as Leaflet from "leaflet";
import { Clock, Maximize2 } from "lucide-react";
import { useT } from "@/i18n/client";
import type { AgentDayView } from "@/lib/sales/agent-day";
import { coords, distance, hms, pointColor, pointStroke, pointTime, routePoints, type RoutePoint } from "@/lib/sales/agent-route";
import { money } from "@/lib/sales/format";

const esc = (s: string) => s.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]!);

/**
 * Карта дня ТП (Leaflet + OpenStreetMap): точки визитов с номерами по порядку отметок, пропущенные точки маршрута, места оформления заказов
 * (GPS телефона), «требует проверки»; первая отметка — зелёная, последняя — красная. Линии маршрута нет: Linko не передаёт GPS-трек.
 * У меток — время по Linko (отметки визита, заказ далеко от точки или без визита), его можно скрыть, когда меток много; по нажатию на
 * метку — точка, время отметки Linko, заказы и расстояние до точки.
 */
export function AgentRouteMap({ view, height = 480 }: { view: AgentDayView; height?: number }) {
  const t = useT();
  const box = useRef<HTMLDivElement>(null);
  const mapRef = useRef<Leaflet.Map | null>(null);
  const layerRef = useRef<Leaflet.LayerGroup | null>(null);
  const LRef = useRef<typeof Leaflet | null>(null);
  const { points } = useMemo(() => routePoints(view), [view]);
  const pointsRef = useRef(points);
  const [showTimes, setShowTimes] = useState(true);
  const showTimesRef = useRef(showTimes);
  // Подписи времени по важности: первая и последняя отметка, потом по порядку визитов; справа от метки, если там занято — слева; занято с
  // обеих сторон (номер другой метки или подпись поважнее) — скрыта до приближения карты.
  const labelsRef = useRef<{ tooltip: Leaflet.Tooltip; icon: HTMLElement | null; half: number }[]>([]);
  const [hiddenLabels, setHiddenLabels] = useState(0);

  /**
   * Все метки в кадре. Сама (открытие, другой день) — без анимации: Leaflet доводит анимацию приближения таймером через 250 мс, и если карту
   * за это время убрали (переход на другую страницу), таймер падает на удалённой карте («_leaflet_pos»). По кнопке — с анимацией.
   */
  function fit(animate = false) {
    const L = LRef.current;
    const map = mapRef.current;
    const pts = pointsRef.current;
    if (!L || !map || pts.length === 0) return;
    if (pts.length === 1) map.setView([pts[0].lat, pts[0].lon], 16, { animate });
    else map.fitBounds(L.latLngBounds(pts.map((p) => [p.lat, p.lon] as [number, number])), { padding: [36, 36], maxZoom: 16, animate });
  }

  function popup(p: RoutePoint): string {
    const s = p.stop;
    const rows: string[] = [`<b>${esc(s.market)}</b>`];
    if (s.address) rows.push(`<span style="color:#6b7280">${esc(s.address)}</span>`);
    if (p.edge === "start" || p.edge === "both") rows.push(`<span style="color:#1f9d6b;font-weight:600">${esc(t("Первая отметка дня"))}</span>`);
    if (p.edge === "end" || p.edge === "both") rows.push(`<span style="color:#dc4c4c;font-weight:600">${esc(t("Последняя отметка дня"))}</span>`);
    if (p.order) {
      const o = p.order;
      rows.push(esc(t("Заказ оформлен в {time} · {sum} сум", { time: hms(o.at) ?? "—", sum: money(o.sum, t) })));
      rows.push(esc(t("Где был телефон: {coords}", { coords: coords(o.lat, o.lon) ?? "—" })));
      rows.push(
        `<span style="color:${o.far ? "#b45309" : "#374151"}">${esc(t("До точки: {d}", { d: distance(o.distanceM, t) }))}${o.far ? ` · ${esc(t("требует проверки"))}` : ""}</span>`,
      );
    } else {
      const marks = s.marks?.length ? s.marks : s.at ? [s.at] : [];
      if (s.status === "done") rows.push(esc(t("Визит отмечен в Linko: {times}", { times: marks.map((m) => hms(m)).join(", ") })));
      if (s.status === "missed") rows.push(esc(t("Точка маршрута — визита не было")));
      if (s.status === "planned") rows.push(esc(t("Точка маршрута — визит ещё впереди")));
      if (s.status === "no_visit") rows.push(esc(t("Заказ без визита")));
      rows.push(`<span style="color:#6b7280">${esc(t("Приход, уход и время в точке Linko не передаёт"))}</span>`);
      for (const o of s.orders) rows.push(esc(t("Заказ {time} · {sum} сум", { time: hms(o.at) ?? "—", sum: money(o.sum, t) })));
      rows.push(`<span style="color:#6b7280">${esc(t("Координаты точки: {coords}", { coords: coords(s.lat, s.lon) ?? "—" }))}</span>`);
    }
    return `<div style="min-width:200px;line-height:1.45">${rows.join("<br/>")}</div>`;
  }

  /**
   * Ставит подпись справа или слева от метки — где она помещается в карту и не ложится на номер другой метки и на подпись поважнее; иначе
   * прячет. Метки за краем карты не считаются.
   */
  function declutter() {
    const frame = box.current?.getBoundingClientRect();
    const map = mapRef.current;
    const icons = [...(box.current?.querySelectorAll<HTMLElement>(".leaflet-marker-icon") ?? [])].map((el) => ({ el, r: el.getBoundingClientRect() }));
    const kept: DOMRect[] = [];
    const hits = (a: DOMRect, b: DOMRect) => a.left < b.right - 1 && a.right > b.left + 1 && a.top < b.bottom - 1 && a.bottom > b.top + 1;
    let hidden = 0;
    const fits = (r: DOMRect) => !frame || (r.left >= frame.left + 2 && r.right <= frame.right - 2);
    const free = (r: DOMRect, icon: HTMLElement | null) => fits(r) && !kept.some((k) => hits(r, k)) && !icons.some((i) => i.el !== icon && hits(r, i.r));
    for (const { tooltip, icon, half } of labelsRef.current) {
      const el = tooltip.getElement();
      const at = tooltip.getLatLng();
      if (!el) continue;
      if (map && at && !map.getBounds().contains(at)) {
        el.style.visibility = "";
        continue;
      }
      let placed: DOMRect | null = null;
      for (const side of ["right", "left"] as const) {
        tooltip.options.direction = side;
        tooltip.options.offset = [side === "right" ? half : -half, 0];
        tooltip.update();
        const r = el.getBoundingClientRect();
        if (free(r, icon)) {
          placed = r;
          break;
        }
      }
      if (!placed) {
        tooltip.options.direction = "right";
        tooltip.options.offset = [half, 0];
        tooltip.update();
        hidden++;
      } else {
        kept.push(placed);
      }
      el.style.visibility = placed ? "" : "hidden";
    }
    setHiddenLabels(hidden);
  }

  function draw() {
    const L = LRef.current;
    const layer = layerRef.current;
    if (!L || !layer) return;
    layer.clearLayers();
    const labels: { tooltip: Leaflet.Tooltip; icon: HTMLElement | null; half: number; rank: number }[] = [];
    // Сначала мелкие метки (заказы), сверху — точки с номерами: номер не закрывается.
    const order = (p: RoutePoint) => (p.kind === "order" ? 0 : p.kind === "missed" || p.kind === "planned" ? 1 : 2);
    for (const p of [...pointsRef.current].sort((a, b) => order(a) - order(b))) {
      const color = pointColor(p);
      let marker: Leaflet.Layer;
      // Половина метки — подпись времени справа от неё.
      let half = 13;
      if (p.kind === "order" && p.edge === null) {
        marker = L.circleMarker([p.lat, p.lon], { radius: 4, color, weight: 2, fillColor: "#ffffff", fillOpacity: 1 });
        half = 5;
      } else if ((p.kind === "missed" || p.kind === "planned") && p.edge === null) {
        marker = L.circleMarker([p.lat, p.lon], { radius: 7, color: "#ffffff", weight: 2, fillColor: color, fillOpacity: 0.95 });
        half = 8;
      } else {
        const text = p.no != null ? String(p.no) : p.kind === "check" ? "!" : "";
        const size = 26;
        marker = L.marker([p.lat, p.lon], {
          icon: L.divIcon({
            className: "",
            iconSize: [size, size],
            iconAnchor: [size / 2, size / 2],
            html: `<div style="width:${size}px;height:${size}px;border-radius:9999px;background:${color};border:3px solid ${pointStroke(p)};box-shadow:0 1px 3px rgba(0,0,0,.35);color:#fff;font:700 11px/20px system-ui,sans-serif;text-align:center">${text}</div>`,
          }),
          zIndexOffset: p.edge ? 1000 : 0,
        });
      }

      marker.bindPopup(popup(p));
      const time = showTimesRef.current ? pointTime(p, t) : null;
      if (time) {
        marker.bindTooltip(esc(time), {
          permanent: true,
          direction: "right",
          offset: [half, 0],
          opacity: 1,
          className: "rounded-md! px-1.5! py-0.5! text-[11px]! font-semibold! leading-4! tabular-nums text-[#1f2937]! shadow-sm!",
        });
      }
      marker.addTo(layer);
      const tooltip = marker.getTooltip();
      if (tooltip) {
        const icon = marker instanceof L.Marker ? (marker.getElement() ?? null) : null;
        labels.push({ tooltip, icon, half, rank: p.edge ? 0 : p.no ?? 500 });
      }
    }
    labelsRef.current = labels.sort((a, b) => a.rank - b.rank);
    requestAnimationFrame(declutter);
  }

  useEffect(() => {
    let cancelled = false;
    (async () => {
      const L = (await import("leaflet")).default;
      if (cancelled || !box.current || mapRef.current) return;
      LRef.current = L;
      const map = L.map(box.current, { zoomControl: true, attributionControl: true }).setView([41.31, 69.28], 11);
      L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", { maxZoom: 19, attribution: "© OpenStreetMap" }).addTo(map);
      layerRef.current = L.layerGroup().addTo(map);
      mapRef.current = map;
      map.on("zoomend resize", declutter);
      draw();
      fit();
    })();
    return () => {
      cancelled = true;
      mapRef.current?.remove();
      mapRef.current = null;
      layerRef.current = null;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Другой день — те же карта и слой: метки заново, вид — по новым точкам.
  useEffect(() => {
    pointsRef.current = points;
    draw();
    fit();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [points]);

  // Время у меток включили или скрыли — метки заново, вид карты не трогаем.
  useEffect(() => {
    showTimesRef.current = showTimes;
    draw();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [showTimes]);

  return (
    <div className="relative overflow-hidden rounded-xl border border-line">
      <div ref={box} style={{ height }} className="w-full bg-muted" aria-label={t("Карта маршрута дня")} />
      {points.length === 0 ? (
        <div className="absolute inset-0 z-[500] grid place-items-center bg-surface-solid/85 px-6 text-center text-sm text-ink-2">
          {t("Нет точек с координатами: в этот день у ТП нет визитов и заказов в Linko")}
        </div>
      ) : (
        <div className="absolute right-3 top-3 z-[500] flex flex-wrap justify-end gap-2">
          <button
            type="button"
            onClick={() => setShowTimes((v) => !v)}
            aria-pressed={showTimes}
            className={`inline-flex h-8 items-center gap-1.5 rounded-lg border bg-surface-solid px-3 text-sm font-medium shadow-md hover:border-accent/40 ${
              showTimes ? "border-accent/50 text-ink" : "border-line-strong text-ink-2"
            }`}
          >
            <Clock aria-hidden className={`size-4 ${showTimes ? "text-accent" : "text-ink-3"}`} />
            {t("Время у меток")}
          </button>
          <button
            type="button"
            onClick={() => fit(true)}
            className="inline-flex h-8 items-center gap-1.5 rounded-lg border border-line-strong bg-surface-solid px-3 text-sm font-medium text-ink shadow-md hover:border-accent/40"
          >
            <Maximize2 aria-hidden className="size-4 text-ink-3" />
            {t("Показать весь маршрут")}
          </button>
        </div>
      )}
      {showTimes && hiddenLabels > 0 && (
        <div className="pointer-events-none absolute bottom-2 left-2 z-[500] rounded-md border border-line bg-surface-solid/90 px-2 py-1 text-xs text-ink-2 shadow-sm">
          {t("Приблизьте карту, чтобы увидеть время у всех меток · скрыто подписей: {n}", { n: hiddenLabels })}
        </div>
      )}
    </div>
  );
}
