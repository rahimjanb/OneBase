import type { Dict } from "../core";

/**
 * Показатели производства (этап 9): страница «Показатели», плитки «неделя к неделе», график и таблица «по дням», «цех к цеху», смены,
 * сырьё, недостаток, простои, работники; ошибка доступа с сервера.
 */
const dict: Dict = {
  // ---------- Страница и вкладка ----------
  "Показатели производства · OneBase": "Ishlab chiqarish ko'rsatkichlari · OneBase",
  "План и факт недели, цеха и смены, брак, отходы, испарение, сырьё, простои и работники — с прошлой неделей и по дням":
    "Haftalik reja va fakt, sexlar va smenalar, yaroqsiz mahsulot, chiqindilar, bug'lanish, xomashyo, to'xtab qolishlar va ishchilar — o'tgan hafta bilan va kunlar bo'yicha",
  "план и факт недели по цехам и сменам, брак, отходы, испарение, сырьё, простои, работники":
    "sexlar va smenalar bo'yicha haftalik reja va fakt, yaroqsiz mahsulot, chiqindilar, bug'lanish, xomashyo, to'xtab qolishlar, ishchilar",
  "Показатели производства видят начальник производства, руководство, мастера цехов и мастера смен.":
    "Ishlab chiqarish ko'rsatkichlarini ishlab chiqarish boshlig'i, rahbariyat, sex ustalari va smena ustalari ko'radi.",
  "Этот цех вам не виден — выберите свой цех.": "Bu sex sizga ko'rinmaydi — o'z sexingizni tanlang.",
  "Показатели ваших цехов": "Sexlaringiz ko'rsatkichlari",
  "Показатели ваших смен": "Smenalaringiz ko'rsatkichlari",
  "Все цеха": "Barcha sexlar",
  "За эту неделю нет утверждённого плана и закрытых смен.": "Bu haftada tasdiqlangan reja va yopilgan smenalar yo'q.",
  "Факт — закрытые и утверждённые смены; план — утверждённые недельные планы цехов (у цеха без плана — план смен). Брак по этапам и видам — в «Технологе».":
    "Fakt — yopilgan va tasdiqlangan smenalar; reja — sexlarning tasdiqlangan haftalik rejalari (rejasi yo'q sexda — smenalar rejasi). Bosqichlar va turlar bo'yicha yaroqsiz mahsulot — «Texnolog»da.",

  // ---------- Неделя к неделе ----------
  "к прошлой неделе: {d}": "o'tgan haftaga nisbatan: {d}",
  "прошлая неделя: {q}": "o'tgan hafta: {q}",
  "утверждённого плана нет": "tasdiqlangan reja yo'q",
  "ждут утверждения смен: {n}": "tasdiqlashni kutayotgan smenalar: {n}",
  "{p} от выпуска с браком": "yaroqsiz bilan birga chiqishning {p}",
  "Отходы, кг": "Chiqindilar, kg",
  "выше нормы — смен: {n}": "me'yordan yuqori — smenalar: {n}",
  "Испарение на выпечке": "Pishirishdagi bug'lanish",
  "{q} кг · вне допуска: {n}": "{q} kg · ruxsatdan tashqari: {n}",
  "Недостаток сырья": "Xomashyo yetishmasligi",
  "не покрыто заказами: {n}": "buyurtmalar bilan qoplanmagan: {n}",
  "позиций с нехваткой нет": "yetishmaydigan pozitsiyalar yo'q",

  // ---------- По дням ----------
  "План и факт по дням, {unit}": "Kunlar bo'yicha reja va fakt, {unit}",
  "к предыдущему дню: {d}": "oldingi kunga nisbatan: {d}",
  "К предыдущему дню": "Oldingi kunga nisbatan",
  "впереди": "oldinda",
  "Смен": "Smenalar",

  // ---------- Цех к цеху и смены ----------
  "Цех к цеху": "Sex va sex",
  "Факт / план": "Fakt / reja",
  "К прошлой неделе": "O'tgan haftaga nisbatan",
  "выше нормы: {n}": "me'yordan yuqori: {n}",
  "ждут: {n}": "kutmoqda: {n}",
  "Результаты смен": "Smenalar natijalari",
  "Закрытых смен за неделю нет.": "Hafta davomida yopilgan smenalar yo'q.",
  "Цех и продукт": "Sex va mahsulot",
  "выше нормы": "me'yordan yuqori",

  // ---------- Сырьё, недостаток, простои ----------
  "Взвешено в сменах недели и разница с прошлой неделей.": "Hafta smenalarida tortilgan va o'tgan haftadan farqi.",
  "Норма и факт расхода — в «Технологе»": "Sarf me'yori va fakti — «Texnolog»da",
  "Взвешенного сырья за неделю нет.": "Hafta davomida tortilgan xomashyo yo'q.",
  "Потребности недели, которых не хватает на складе.": "Omborda yetishmaydigan haftalik ehtiyojlar.",
  "Все потребности": "Barcha ehtiyojlar",
  "Нехватки сырья на неделю нет.": "Haftaga xomashyo yetishmasligi yo'q.",
  "не покрыто: {q}": "qoplanmagan: {q}",
  "Нужна закупка": "Xarid kerak",
  "Простои по причинам": "Sabablar bo'yicha to'xtab qolishlar",
  "Всего: {t}": "Jami: {t}",
  "Простоев за неделю не было.": "Hafta davomida to'xtab qolishlar bo'lmadi.",
  "случаев: {n}": "holatlar: {n}",

  // ---------- Работники ----------
  "Эффективность работников": "Ishchilar samaradorligi",
  "По составу закрытых смен: выработка за смену — годный выход смены, делённый на число работавших.":
    "Yopilgan smenalar tarkibi bo'yicha: smenadagi unumdorlik — smenaning yaroqli chiqishi ishlaganlar soniga bo'lingan.",
  "Смен с составом за неделю нет.": "Hafta davomida tarkibli smenalar yo'q.",
  "Работник": "Ishchi",
  "Пропуски": "Kelmaganlar",
  "% плана смен": "Smenalar rejasining %",
  "Выработка за смену": "Smenadagi unumdorlik",
};

export default dict;
