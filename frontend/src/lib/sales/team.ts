// «Продажи → Моя команда» супервайзера (/api/sales/team): его ТП, их продажи, точки и свой KPI. Цифры считает сервер (SalesAnalytics.Team).

import type { CategoryCard, IndicatorPlan, KpiTiles, NewMarket, Period, SilentMarket, TeamRow } from "./types";

/** Регион территории: сколько ТП команды в нём работает в этом месяце; open — страница региона открыта (СВР без своей команды). */
export type TeamRegion = { id: string; name: string; agents: number; open: boolean };

/**
 * chosen — команда отмечена в окне пользователя (иначе — все ТП его регионов). kpi — плитки, как у региона, только по ТП команды (план — планы
 * ТП из Linko). indicators — свой KPI СВР из Linko. silent — точки команды из прошлого месяца, которые в этом ещё не купили (prevMarkets — их
 * база, silentRevenue — их выручка в прошлом месяце); newMarkets — купили у ТП команды впервые за два месяца.
 */
export type TeamView = {
  period: Period;
  supervisor: string | null;
  supervisorId: number | null;
  chosen: boolean;
  regions: TeamRegion[];
  kpi: KpiTiles;
  indicators: IndicatorPlan[];
  agents: TeamRow[];
  categories: CategoryCard[];
  prevMarkets: number;
  silentRevenue: number;
  silent: SilentMarket[];
  newMarkets: NewMarket[];
};
