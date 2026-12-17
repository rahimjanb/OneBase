import type { Dict } from "../core";

/** «Все регионы»: строка «Итого», «План на дату» с выбором дня, «Вып. на дату» (17.12.2026). Слова — как у соседних колонок таблицы. */
const salesRegionsTotal: Dict = {
  "План на": "Reja sanasi",
  "День, на который считается план": "Reja hisoblanadigan kun",
  "План на {date}, кг": "{date} holatiga reja, kg",
  "Вып. на дату": "Sanaga baj.",
  "Без плана: {list} — их факт входит в «Факт в плане» итога, план — нет.":
    "Rejasiz: {list} — ularning fakti jami «Rejadagi fakt»ga kiradi, rejasi — yo'q.",
  "План — РОП или «Завод» (переключатель «План» вверху), «факт в плане» — все продажи региона; если планов регионов на месяц нет — план и факт ТП с планом в Linko. «Вып.» — факт в плане ÷ план месяца. «План на дату» — часть плана, которая к этому дню должна быть набрана по обычному ходу месяца (та же доля, что у прогноза: начало месяца медленнее конца, воскресенье — полдня); «Отклонение» — факт в плане − план на дату, «Вып. на дату» — факт в плане ÷ план на дату (на отчётный день совпадает с прогнозом выполнения). «Факт всего» — все продажи региона. Прогноз — факт, растянутый на месяц по обычному ходу месяца; у закрытого месяца прогноза нет. Страйк — заказы ТП региона, принятые в месяце ÷ их выполненные визиты (бывает больше 100%); «без заказа» — визиты минус заказы. АКБ / план — точки с чистой покупкой и сумма планов АКБ ТП из Linko (процент — по АКБ ТП с планом). «Итого» — те же правила по всем регионам: кг, выручка, «без заказа», «у курьера» и флаги — суммы строк, проценты — из общих сумм (не среднее регионов), АКБ — точки без повторов. Строки из одних нулей (канал в идущем месяце, филиал без продаж и ТП) не показываются.":
    "Reja — ROP yoki «Zavod» (yuqoridagi «Reja» almashtirgichi), «rejadagi fakt» — mintaqaning barcha sotuvi; agar oyga mintaqa rejalari bo'lmasa — Linko'da rejasi bor TP reja va fakti. «Baj.» — rejadagi fakt ÷ oy rejasi. «Sanaga reja» — oyning odatiy yurishi bo'yicha shu kungacha bajarilishi kerak bo'lgan reja qismi (prognozdagi ulushning o'zi: oy boshi oxiridan sekinroq, yakshanba — yarim kun); «Og'ish» — rejadagi fakt − sanaga reja, «Sanaga baj.» — rejadagi fakt ÷ sanaga reja (hisobot kunida bajarilish prognoziga teng). «Jami fakt» — mintaqaning barcha sotuvi. Prognoz — fakt oyning odatiy yurishi bo'yicha butun oyga cho'zilgan; yopilgan oyda prognoz yo'q. Strayk — oy ichida qabul qilingan mintaqa TP buyurtmalari ÷ ularning bajarilgan tashriflari (100% dan oshishi mumkin); «buyurtmasiz» — tashriflar minus buyurtmalar. AKB / reja — sof xaridi bor nuqtalar va Linko'dagi TP AKB rejalari yig'indisi (foiz — rejasi bor TP AKB bo'yicha). «Jami» — barcha mintaqalar bo'yicha o'sha qoidalar: kg, tushum, «buyurtmasiz», «kuryerda» va belgilar — qatorlar yig'indisi, foizlar — umumiy yig'indilardan (mintaqalar o'rtachasi emas), AKB — takrorlanmagan nuqtalar. Faqat nollardan iborat qatorlar (joriy oydagi kanal, sotuvi va TP'si yo'q filial) ko'rsatilmaydi.",
};

export default salesRegionsTotal;
