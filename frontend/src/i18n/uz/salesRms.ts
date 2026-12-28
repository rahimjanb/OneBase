import type { Dict } from "../core";

/** «Продажи → Все РМ» (27.12): статусы и прогресс региональных менеджеров и их команд. */
const salesRms: Dict = {
  // Вкладка и заголовок.
  "статусы и прогресс РМ и их команд": "RM va ularning jamoalari holati va o'sishi",
  "Все РМ · Продажи": "Barcha RM · Savdo",
  "{month} · {plan} · {n} {rm}, их команды и прогресс": "{month} · {plan} · {n} {rm}, ularning jamoalari va o'sishi",
  "{month} · {plan} · {n} {rm}, его команда и прогресс": "{month} · {plan} · {n} {rm}, uning jamoasi va o'sishi",
  "региональный менеджер": "hududiy menejer",
  "региональных менеджера": "hududiy menejer",
  "региональных менеджеров": "hududiy menejer",
  "Региональных менеджеров нет: в «Пользователях» дайте пользователю роль «РМ» и выберите его регионы.":
    "Hududiy menejerlar yo'q: «Foydalanuvchilar»da foydalanuvchiga «RM» rolini bering va uning mintaqalarini tanlang.",
  "Регионы в профиле не указаны": "Profilda mintaqalar ko'rsatilmagan",

  // Плитки итога.
  "Отклонение {kg} кг": "Og'ish {kg} kg",
  "{kg} кг к концу месяца": "oy oxiriga {kg} kg",
  "РМ в графике": "Jadvaldagi RM",
  "Отстают {w} · сильно {b}": "Ortda {w} · kuchli {b}",
  "ТП в графике": "Jadvaldagi TP",
  "Отстают {w} · сильно {b} · без плана {p}": "Ortda {w} · kuchli {b} · rejasiz {p}",
  "Вакансии ТП": "TP vakansiyalari",
  "Супервайзеров {n}": "Supervayzerlar {n}",

  // Поиск, сортировка, раскрытие.
  "РМ, регион, супервайзер или ТП": "RM, mintaqa, supervayzer yoki TP",
  "Поиск: РМ, регион, супервайзер или ТП": "Qidiruv: RM, mintaqa, supervayzer yoki TP",
  "Свернуть все": "Hammasini yig'ish",
  "Раскрыть все": "Hammasini ochish",
  "Найдено РМ: {n}": "Topilgan RM: {n}",
  "Сначала отстающие": "Avval ortda qolganlar",
  "Выполнение на дату": "Sanaga bajarilish",
  "Отклонение от плана на дату": "Sanadagi rejadan og'ish",

  // Карточка РМ.
  "План на дату: {kg} кг": "Sanaga reja: {kg} kg",
  "{n} СВ": "{n} SV",
  "Вакансий {n}": "Vakansiyalar {n}",
  "На дату": "Sanaga",
  "Отстаёт": "Ortda",
  "Сильно отстаёт": "Kuchli ortda",
  "Нет плана": "Reja yo'q",

  // Команда РМ.
  "Регионы и супервайзеры": "Mintaqalar va supervayzerlar",
  "ТП команды": "Jamoa TP'lari",
  "Фильтр ТП": "TP filtri",
  "Отстают": "Ortda qolmoqda",
  "Сильно отстают": "Kuchli ortda qolmoqda",
  "Нет ТП под этот фильтр.": "Bu filtrga mos TP yo'q.",

  // Кадры (HR) и опоздания.
  "Регионы РМ не совпали по названию ни с одним участком «Численности по регионам» HR.":
    "RM mintaqalari nomi bo'yicha HR «Hududlar bo'yicha xodimlar soni»dagi birorta uchastka bilan mos kelmadi.",
  "Кадры: участков HR нет": "Kadrlar: HR uchastkalari yo'q",
  "По HR: ТП — план {tp}, факт {tpFact}, вакансий {v}; СВР — план {svr}, факт {svrFact}":
    "HR bo'yicha: TP — reja {tp}, fakt {tpFact}, vakansiyalar {v}; SVR — reja {svr}, fakt {svrFact}",
  "ТП {n}": "TP {n}",
  "СВР {n}": "SVR {n}",
  "Не хватает:": "Yetishmaydi:",
  "Штат укомплектован": "Shtat to'liq",
  "Опоздания: графиков нет": "Kechikishlar: jadval yo'q",
  "Опоздания: нет данных": "Kechikishlar: ma'lumot yo'q",
  "ТП с графиком: {n}; опаздывали: {late}; ранних уходов: {early}": "Jadvali bor TP: {n}; kechikkan: {late}; erta ketishlar: {early}",
  "Опозданий нет · прогулов {n}": "Kechikish yo'q · progullar {n}",
  "Опозданий нет": "Kechikish yo'q",
  "Опоздания: {n} раз · {agents} ТП · {time}": "Kechikishlar: {n} marta · {agents} TP · {time}",
  "прогулов {n}": "progullar {n}",
  "Опозданий {n} ({time}), прогулов {a}, ранних уходов {e}": "Kechikishlar {n} ({time}), progullar {a}, erta ketishlar {e}",
  "в Linko · супервайзеров {n}": "Linko'da · supervayzerlar {n}",
  "СВР {svr} · по HR: план ТП {plan}, факт {fact}, вакансий {v}": "SVR {svr} · HR bo'yicha: TP rejasi {plan}, fakt {fact}, vakansiyalar {v}",
  "Регионы РМ не совпали с участками HR": "RM mintaqalari HR uchastkalari bilan mos kelmadi",
  "у {n} ТП из {m} с графиком · {time} · прогулов {a}": "jadvali bor {m} TP dan {n} tasida · {time} · progullar {a}",
  "Графиков работы ТП нет — опоздания не считаются": "TP ish jadvallari yo'q — kechikishlar hisoblanmaydi",
  "Нет данных «Рабочего времени»": "«Ish vaqti» ma'lumotlari yo'q",
  "Кадры HR не показаны: регионы РМ не совпали по названию ни с одним участком «Численности по регионам».":
    "HR kadrlari ko'rsatilmadi: RM mintaqalari nomi bo'yicha «Hududlar bo'yicha xodimlar soni»dagi birorta uchastka bilan mos kelmadi.",
  "Кадры по участкам HR": "HR uchastkalari bo'yicha kadrlar",
  "Участок HR": "HR uchastkasi",
  "Регионы продаж": "Savdo mintaqalari",
  "ТП план": "TP reja",
  "ТП факт": "TP fakt",
  "Вакансий ТП": "TP vakansiyalari",
  "СВР план": "SVR reja",
  "СВР факт": "SVR fakt",
  "не вводили": "kiritilmagan",
  "Опоздания ТП": "TP kechikishlari",
  "Больше нехватка людей": "Odam yetishmasligi ko'proq",
  "Больше опозданий": "Kechikishlar ko'proq",
  "Опаздывают": "Kechikmoqda",

  // Как считается.
  "Статус РМ — по выполнению плана на дату (в начале месяца — по прогнозу): зелёный от 90 %, оранжевый от 60 %, ниже — красный; выполнение за месяц до конца месяца не красим. Чёрная метка на шкале — где РМ должен быть по плану на дату. РМ — пользователи OneBase с ролью «РМ»; его команда — регионы из окна пользователя (выбранные регионы и регионы его направлений), супервайзеры — из настроек регионов. Статус ТП — по прогнозу выполнения его плана из Linko (у ТП с планом только в сумах — по выручке). Кадры — «Численность по регионам» HR: регионы продаж РМ совпадают с участками HR по названию; план — норматив «Штата и норматива», факт вводят РМ и HR, нехватка участка = план − факт. Опоздания — «Рабочее время» за месяц по сегодня, только у ТП с графиком.":
    "RM holati — sanaga reja bajarilishi bo'yicha (oy boshida — prognoz bo'yicha): 90 % dan yashil, 60 % dan to'q sariq, pastroq — qizil; oylik bajarilish oy tugaguncha rangsiz. Shkaladagi qora belgi — RM sanaga reja bo'yicha qayerda bo'lishi kerakligi. RM — OneBase'dagi «RM» rolli foydalanuvchilar; uning jamoasi — foydalanuvchi oynasidagi mintaqalar (tanlangan mintaqalar va uning yo'nalishlari mintaqalari), supervayzerlar — mintaqa sozlamalaridan. TP holati — Linko'dagi rejasi bajarilishi prognozi bo'yicha (faqat so'mda rejasi bor TP — tushum bo'yicha). Kadrlar — HR «Hududlar bo'yicha xodimlar soni»: RM savdo mintaqalari HR uchastkalari bilan nomi bo'yicha moslanadi; reja — «Shtat va normativ» normativi, faktni RM va HR kiritadi, uchastka yetishmovchiligi = reja − fakt. Kechikishlar — oy boshidan bugungacha «Ish vaqti», faqat jadvali bor TP uchun.",
};

export default salesRms;
