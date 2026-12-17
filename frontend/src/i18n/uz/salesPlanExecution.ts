import type { Dict } from "../core";

/** «Продажи → Выполнение плана» (17.12): отставание от плана по регионам и ТП, пороги цвета в «Настройки продаж → Цели». */
const salesPlanExecution: Dict = {
  // Вкладка и заголовок страницы.
  "отставание по регионам и ТП": "mintaqalar va TP bo'yicha ortda qolish",
  "Выполнение плана · Продажи": "Reja bajarilishi · Savdo",
  "Выполнение плана · {unit}": "Reja bajarilishi · {unit}",
  "{month} · {plan} · отставание по регионам и ТП": "{month} · {plan} · mintaqalar va TP bo'yicha ortda qolish",
  "планы ТП в сумах": "TP so'mdagi rejalari",
  "планы ТП из Linko": "Linko'dan TP rejalari",

  // Колонки таблицы и подсказки.
  "утверждённый план месяца": "oyning tasdiqlangan rejasi",
  "План в день": "Kunlik reja",
  "план ÷ рабочих дней месяца": "reja ÷ oydagi ish kunlari",
  "накопительный план на отчётный день": "hisobot kuniga jamlangan reja",
  "Факт продажи": "Haqiqiy savdo",
  "продажи с 1-го числа": "1-sanadan beri savdo",
  "Факт %": "Fakt %",
  "факт ÷ план месяца": "fakt ÷ oylik reja",
  "Отставание": "Ortda qolish",
  "факт − план на дату: минус — отстаём, плюс — опережаем": "fakt − sanaga reja: minus — ortdamiz, plyus — oldindamiz",
  "Отставание %": "Ortda qolish %",
  "отставание ÷ план месяца": "ortda qolish ÷ oylik reja",
  "В день по плану": "Reja uchun kuniga",
  "(план − факт) ÷ оставшиеся рабочие дни": "(reja − fakt) ÷ qolgan ish kunlari",
  "факт ÷ план на дату: сколько плана выйдет к концу месяца при нынешнем темпе":
    "fakt ÷ sanaga reja: joriy sur'atda oy oxirida rejaning qanchasi bajariladi",

  // Сортировка на телефоне.
  "Сильнее отстают": "Ko'proq ortda",
  "Сильнее опережают": "Ko'proq oldinda",
  "Больше продали": "Ko'proq sotgan",
  "Меньше продали": "Kamroq sotgan",
  "Ниже % плана": "Reja % past",
  "Выше % плана": "Reja % yuqori",

  // Фильтры, строки регионов и ТП.
  "Все ТП": "Barcha TP",
  "план — сумма планов ТП": "reja — TP rejalari yig'indisi",
  "продажи в чужом регионе, план — в своём": "boshqa mintaqadagi savdo, reja — o'z mintaqasida",
  "нажмите на регион — его ТП": "mintaqani bosing — uning TP lari",
  "Регионов с планом или продажами за этот месяц нет": "Bu oy uchun rejasi yoki savdosi bor mintaqalar yo'q",
  "офис, каналы и продавцы вне команды — без плана": "ofis, kanallar va jamoadan tashqari sotuvchilar — rejasiz",
  "Утверждённый план региона — {region}, сумма планов его ТП в Linko — {agents}":
    "Mintaqaning tasdiqlangan rejasi — {region}, uning TP larining Linko'dagi rejalari yig'indisi — {agents}",
  "факт {fact} из {plan} · {lag} · нужно в день {req}": "fakt {fact} / {plan} · {lag} · kuniga kerak {req}",
  "факт {fact} · плана нет": "fakt {fact} · reja yo'q",
  "Прочие продажи: {v} — офис, каналы и продавцы вне команды": "Boshqa sotuvlar: {v} — ofis, kanallar va jamoadan tashqari sotuvchilar",

  // Рабочие дни и цвета.
  "Месяц закрыт · рабочих дней {total}": "Oy yopilgan · ish kunlari {total}",
  "Рабочих дней в месяце {total} · прошло {passed} · осталось {left}": "Oydagi ish kunlari {total} · o'tdi {passed} · qoldi {left}",
  "(сегодняшний день идёт — засчитан долей продаж)": "(bugungi kun davom etmoqda — savdo ulushi bilan hisoblangan)",
  "праздники: {list}": "bayramlar: {list}",
  "Цвета": "Ranglar",
  "от {good} плана на дату": "sanaga rejaning {good} dan",
  "ниже {bad}": "{bad} dan past",

  // Плитки.
  "Общий план": "Umumiy reja",
  "в день {v}": "kuniga {v}",
  "по плану на дату {v}": "sanaga reja bo'yicha {v}",
  "с 1-го числа": "1-sanadan beri",
  "метка — план на дату": "belgi — sanaga reja",
  "на дату должно быть {pct}": "sanaga {pct} bo'lishi kerak",
  "Общее отставание": "Umumiy ortda qolish",
  "{pct} от плана · минус — отстаём": "rejadan {pct} · minus — ortdamiz",
  "≈ {v} к концу месяца · нужно {d} в день": "oy oxiriga ≈ {v} · kuniga {d} kerak",
  "≈ {v} к концу месяца": "oy oxiriga ≈ {v}",
  "прогноза ещё нет": "prognoz hali yo'q",

  // Как считается.
  "В сумах планов регионов нет: план региона — сумма планов его ТП в сумах из Linko, факт — их выручка. «Итого» — как плитка «Выручка / план» во «Вторичке»: ТП с планом в сумах и их выручка; регионы без плана в сумах в итог не входят.":
    "So'mda mintaqa rejalari yo'q: mintaqa rejasi — uning TP larining Linko'dagi so'mdagi rejalari yig'indisi, fakt — ularning tushumi. «Jami» — «Ikkilamchi savdo»dagi «Tushum / reja» plitkasidek: so'mda rejasi bor TP lar va ularning tushumi; so'mda rejasi yo'q mintaqalar jamiga kirmaydi.",
  "Планов регионов на этот месяц нет: план региона — сумма планов его ТП из Linko, факт — их продажи. «Итого» — как во «Вторичке»: регионы без плана в итог не входят (их продажи не выполняют чужой план).":
    "Bu oy uchun mintaqa rejalari yo'q: mintaqa rejasi — uning TP larining Linko'dagi rejalari yig'indisi, fakt — ularning savdosi. «Jami» — «Ikkilamchi savdo»dagidek: rejasiz mintaqalar jamiga kirmaydi (ularning savdosi boshqaning rejasini bajarmaydi).",
  "План региона — {plan}, как во «Вторичке»; план ТП — его план из Linko (в своём регионе). Регион без плана входит в итог только фактом.":
    "Mintaqa rejasi — {plan}, «Ikkilamchi savdo»dagidek; TP rejasi — uning Linko'dagi rejasi (o'z mintaqasida). Rejasiz mintaqa jamiga faqat fakt bilan kiradi.",
  "План в день = план ÷ рабочих дней месяца; по плану = план в день × прошедшие рабочие дни; отставание = факт − по плану; отставание % = отставание ÷ план; в день по плану = (план − факт) ÷ оставшиеся рабочие дни; прогноз = факт ÷ по плану. Рабочие дни — понедельник–суббота без праздников из справочника OneBase; идущий сегодняшний день засчитывается долей уже пришедших продаж.":
    "Kunlik reja = reja ÷ oydagi ish kunlari; reja bo'yicha = kunlik reja × o'tgan ish kunlari; ortda qolish = fakt − reja bo'yicha; ortda qolish % = ortda qolish ÷ reja; reja uchun kuniga = (reja − fakt) ÷ qolgan ish kunlari; prognoz = fakt ÷ reja bo'yicha. Ish kunlari — dushanba–shanba, OneBase ma'lumotnomasidagi bayramlarsiz; davom etayotgan bugungi kun kelgan savdo ulushi bilan hisoblanadi.",
  "Цвет — по прогнозу: пороги меняются в «Настройки продаж → Цели». Данные обновляются после каждой синхронизации Linko.":
    "Rang — prognoz bo'yicha: chegaralar «Savdo sozlamalari → Maqsadlar»da o'zgartiriladi. Ma'lumotlar har bir Linko sinxronlashidan keyin yangilanadi.",

  // «Настройки продаж → Цели»: пороги цвета.
  "«Выполнение плана»: зелёный от": "«Reja bajarilishi»: yashil chegarasi",
  "факт к плану на дату — план выполняется": "sanaga rejaga nisbatan fakt shundan yuqori — reja bajarilmoqda",
  "«Выполнение плана»: красный ниже": "«Reja bajarilishi»: qizil chegarasi",
  "между порогами — жёлтый": "chegaralar orasida — sariq",
};

export default salesPlanExecution;
