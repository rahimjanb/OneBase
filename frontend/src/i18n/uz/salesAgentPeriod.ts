import type { Dict } from "../core";

/**
 * «Продажи → ТП → Показатели → Аналитика за период»: период, главное, продажи по категориям, АКБ и клиентская база —
 * components/sales/AgentPeriodPanel.tsx, lib/sales/agent-period.ts.
 */
const dict: Dict = {
  // Шапка и период
  "Аналитика за период": "Davr bo'yicha tahlil",
  "Период аналитики": "Tahlil davri",
  "не больше {n} дней": "{n} kundan oshmasin",
  "Показан этот месяц.": "Shu oy ko'rsatildi.",
  "Укажите начало и конец периода.": "Davrning boshi va oxirini kiriting.",
  "Период не может заканчиваться позже сегодняшнего дня.": "Davr bugungi kundan keyin tugashi mumkin emas.",
  "Начало периода позже конца.": "Davr boshi oxiridan keyin.",
  "Период — не больше 92 дней.": "Davr — 92 kundan oshmasin.",
  "Аналитику за период загрузить не удалось — обновите страницу.": "Davr bo'yicha tahlilni yuklab bo'lmadi — sahifani yangilang.",

  // Главное
  "Разные точки с выполненным визитом Linko за период": "Davr ichida Linko tashrifi bajarilgan turli nuqtalar",
  "отметок визитов: {n}": "tashrif belgilari: {n}",
  "Точек с продажами": "Sotuvli nuqtalar",
  "Посещённые точки, где в день визита ТП взял заказ": "Tashrif kuni TP buyurtma olgan nuqtalar",
  "ещё заказов без визита: {n}": "yana tashrifsiz buyurtmalar: {n}",
  "заказ в день визита": "tashrif kuni buyurtma",
  "Точек без продаж": "Sotuvsiz nuqtalar",
  "Посещённые точки без заказа в день визита": "Tashrif kuni buyurtma bo'lmagan nuqtalar",
  "посещены, заказа нет": "borilgan, buyurtma yo'q",
  "Общий объём": "Umumiy hajm",
  "{sum} сум": "{sum} so'm",
  "Точки с отгрузкой за период по правилу «Продаж»: чистый вес больше нуля": "«Savdo» qoidasi bo'yicha davr ichida jo'natma bo'lgan nuqtalar: sof og'irlik noldan katta",
  "{active} из {base} в базе · {pct}": "bazadagi {base} tadan {active} tasi · {pct}",
  "+{n} вне базы": "+{n} bazadan tashqari",
  "клиентской базы в Linko нет": "Linkoda mijozlar bazasi yo'q",
  "Точек с продажами ÷ посещено точек": "Sotuvli nuqtalar ÷ borilgan nuqtalar",
  "Конверсия в продажи": "Sotuvga konversiya",
  "{a} из {b} посещённых точек": "borilgan {b} ta nuqtadan {a} tasi",
  "Визиты, точки с продажами, объём и категории — заказы, взятые ТП за период (по дню оформления, все статусы, кроме отменённых; без «Завода»), как во вкладке «День ТП». Доля категории — её вес ÷ весь проданный вес. АКБ — по правилу «Продаж»: точки с отгрузкой за период (по дате приёмки, за вычетом возвратов, чистый вес больше нуля).":
    "Tashriflar, sotuvli nuqtalar, hajm va toifalar — TP davr ichida olgan buyurtmalar (rasmiylashtirilgan kun bo'yicha, bekor qilinganlardan tashqari barcha holatlar; «Zavod»siz), «TP kuni» bo'limidagi kabi. Toifa ulushi — uning og'irligi ÷ butun sotilgan og'irlik. AKB — «Savdo» qoidasi bo'yicha: davr ichida jo'natma bo'lgan nuqtalar (qabul qilingan sana bo'yicha, qaytarishlar ayirilgan, sof og'irlik noldan katta).",
  "Отгрузки есть по {date}.": "Jo'natmalar {date} gacha bor.",
  "Заказы Linko обновлены: {date}.": "Linko buyurtmalari yangilangan: {date}.",

  // Продажи по категориям
  "Продажи по категориям": "Toifalar bo'yicha sotuvlar",
  "всего {n} т": "jami {n} t",
  "За период ТП не взял ни одного заказа.": "Davr ichida TP birorta ham buyurtma olmagan.",
  "Другие товары": "Boshqa tovarlar",
  "Не продавались: {list}": "Sotilmagan: {list}",

  // АКБ и клиентская база
  "АКБ — активная клиентская база": "AKB — faol mijozlar bazasi",
  "{active} из {base} точек базы активны": "bazadagi {base} ta nuqtadan {active} tasi faol",
  "Клиентская база": "Mijozlar bazasi",
  "точки, за которыми ТП закреплён в Linko": "Linkoda TPga biriktirilgan nuqtalar",
  "Активные точки (АКБ)": "Faol nuqtalar (AKB)",
  "из базы {in}, вне базы {out}": "bazadan {in}, bazadan tashqari {out}",
  "отгрузка за период, чистый вес больше нуля": "davr ichida jo'natma, sof og'irlik noldan katta",
  "Точек с заказами за период (с визитом и без)": "Davr ichida buyurtmali nuqtalar (tashrif bilan va tashrifsiz)",
  "ТП взял заказ; из базы {n}": "TP buyurtma olgan; bazadan {n}",
  "У курьера": "Kuryerda",
  "заказ «отдан» ещё не доставлен — точка войдёт в АКБ после доставки": "«berilgan» buyurtma hali yetkazilmagan — nuqta yetkazilgandan keyin AKBga kiradi",
  "ещё {n} — у курьера": "yana {n} — kuryerda",
  "% активных от базы": "Bazadan faollar %",
  "активные точки базы ÷ клиентская база": "bazaning faol nuqtalari ÷ mijozlar bazasi",
};

export default dict;
