import type { Dict } from "../core";

/**
 * «Продажи → Рабочее время» (17.12): графики ТП, начало и окончание рабочего дня, опоздания, ранний уход, переработка, отчёт, настройки,
 * «Мой рабочий график» ТП, выбор ТП в окне пользователя; тексты сервера (ошибки, уведомления) — шаблонами.
 */
const salesWorkTime: Dict = {
  // Раздел и страницы.
  "Рабочее время": "Ish vaqti",
  "графики и опоздания ТП": "TP jadvallari va kechikishlari",
  "Рабочее время · Продажи": "Ish vaqti · Savdo",
  "Мой рабочий график": "Mening ish jadvalim",
  "Смена, начало и окончание рабочего дня, опоздания": "Smena, ish kunining boshlanishi va tugashi, kechikishlar",
  "Графики ТП, начало и окончание рабочего дня, опоздания, ранний уход, переработка":
    "TP jadvallari, ish kunining boshlanishi va tugashi, kechikishlar, erta ketish, qo'shimcha ish",
  "Графики работы ТП": "TP ish jadvallari",
  "Назначать графики работы ТП и разовые изменения на дату, исправлять отметки начала и окончания дня, выгружать отчёт о рабочем времени — только ТП своего охвата продаж.":
    "TP ish jadvallarini va sanaga bir martalik o'zgarishlarni belgilash, kun boshlanishi va tugashi belgilarini tuzatish, ish vaqti hisobotini yuklab olish — faqat o'z savdo qamrovidagi TP uchun.",

  // Статусы дня и источники отметок.
  "Смена не началась": "Smena boshlanmagan",
  "Ждём данные Linko": "Linko ma'lumotlari kutilmoqda",
  "Нет окончания": "Tugash belgisi yo'q",
  "исправление": "tuzatish",
  "визит Linko": "Linko tashrifi",
  "рабочее время::Переработка": "Qo'shimcha ish",

  // Сетка графика и пресеты.
  "Пн–Пт 09:00–18:00": "Du–Ju 09:00–18:00",
  "Пн–Сб 09:00–18:00": "Du–Sh 09:00–18:00",
  "Пн–Пт 09:00–18:00, Сб 09:00–14:00": "Du–Ju 09:00–18:00, Sh 09:00–14:00",
  "Заполнить:": "To'ldirish:",
  "Рабочий": "Ish kuni",
  "Перерыв с": "Tanaffus boshlanishi",
  "{day} — рабочий день": "{day} — ish kuni",
  "Все дни выходные": "Barcha kunlar dam olish",
  "Выходной (разово)": "Dam olish kuni (bir martalik)",
  "Праздник: {name}": "Bayram: {name}",
  "перерыв": "tanaffus",
  "перерыв {time}": "tanaffus {time}",

  // Строки дня.
  "уже {d}": "allaqachon {d}",
  "ранний уход {d}": "erta ketish {d}",
  "переработка {d}": "qo'shimcha ish {d}",
  "до конца смены {d}": "smena tugashiga {d}",
  "Последняя отметка визита Linko за сегодня — не окончание дня": "Bugungi oxirgi Linko tashrif belgisi — kun tugashi emas",
  "последний визит {time}": "oxirgi tashrif {time}",
  "разовое изменение": "bir martalik o'zgarish",
  "Факт. начало": "Haqiqiy boshlanish",
  "Факт. окончание": "Haqiqiy tugash",
  "Осталось до конца смены": "Smena tugashiga qoldi",

  // «Мой рабочий график».
  "Время — по Ташкенту. Опоздание — позже начала смены больше чем на {n} мин.": "Vaqt — Toshkent bo'yicha. Kechikish — smena boshlanishidan {n} daqiqadan ko'proq keyin.",
  "Мой график": "Mening jadvalim",
  "График не назначен — обратитесь к руководителю.": "Jadval belgilanmagan — rahbaringizga murojaat qiling.",
  "Действует с {date}": "{date} dan amal qiladi",
  "История опозданий": "Kechikishlar tarixi",
  "Опозданий за период нет.": "Davr mobaynida kechikishlar yo'q.",
  "Отработанные дни": "Ishlangan kunlar",
  "Полных дней": "To'liq kunlar",
  "С началом и окончанием, без опоздания и раннего ухода": "Boshlanish va tugash bilan, kechikish va erta ketishsiz",

  // Карточка ТП: график, разовые изменения, исправления, журнал.
  "График снят с {date}.": "Jadval {date} dan olib tashlandi.",
  "График сохранён с {date}.": "Jadval {date} dan saqlandi.",
  "Разовое изменение сохранено.": "Bir martalik o'zgarish saqlandi.",
  "Назначить график": "Jadval belgilash",
  "Разово изменить день": "Kunni bir martalik o'zgartirish",
  "График не назначен.": "Jadval belgilanmagan.",
  "Прежний график не удаляется — новая версия действует с выбранной даты, прошлые дни считаются по прежней.":
    "Avvalgi jadval o'chirilmaydi — yangi versiya tanlangan sanadan amal qiladi, o'tgan kunlar avvalgisi bo'yicha hisoblanadi.",
  "Снять график с этой даты": "Jadvalni shu sanadan olib tashlash",
  "Сохранить время на этот день": "Shu kun uchun vaqtni saqlash",
  "Сделать выходным": "Dam olish kuni qilish",
  "История графика ({n})": "Jadval tarixi ({n})",
  "без графика": "jadvalsiz",
  "действует": "amalda",
  "Разовые изменения ({n})": "Bir martalik o'zgarishlar ({n})",
  "снято": "olib tashlangan",
  "Разовое изменение снято.": "Bir martalik o'zgarish olib tashlandi.",
  "Исправить": "Tuzatish",
  "Отметка": "Belgi",
  "Окончание дня": "Kun tugashi",
  "Причина (обязательно)": "Sabab (majburiy)",
  "Сохранить исправление": "Tuzatishni saqlash",
  "Журнал отметок": "Belgilar jurnali",
  "записано {time}": "{time} da yozilgan",

  // Руководитель: день.
  "РМ (направление)": "RM (yo'nalish)",
  "Визиты Linko загружены {time}.": "Linko tashriflari {time} da yuklangan.",
  "Визиты Linko ещё не загружались.": "Linko tashriflari hali yuklanmagan.",
  "Завершили": "Yakunlaganlar",
  "Не начали": "Boshlamaganlar",
  "Начали позже допуска или ещё не начали после начала смены": "Ruxsat etilgandan kech boshlagan yoki smena boshlangandan keyin hali boshlamagan",
  "Без графика: {n} ТП — опоздание и отсутствие у них не считаются.": "Jadvalsiz: {n} TP — ularda kechikish va kelmaslik hisoblanmaydi.",
  "Рабочее время ТП за день": "TP ning kunlik ish vaqti",
  "По этим фильтрам ТП нет.": "Bu filtrlar bo'yicha TP yo'q.",
  "В охвате нет ТП с данными за этот месяц.": "Qamrovda shu oy uchun ma'lumotli TP yo'q.",

  // Руководитель: отчёт.
  "ТП в отчёте": "Hisobotdagi TP",
  "Итоги по ТП": "TP bo'yicha yakunlar",
  "Дней по графику": "Jadval bo'yicha kunlar",
  "Начал": "Boshlagan",
  "Опоздание, всего": "Kechikish, jami",
  "По графику, ч": "Jadval bo'yicha, soat",
  "Дни без окончания / работа в выходной": "Tugashsiz kunlar / dam olish kunida ish",
  "Без окончания / в выходной": "Tugashsiz / dam olish kunida",
  "Нарушения по дням ({n})": "Kunlar bo'yicha qoidabuzarliklar ({n})",

  // Руководитель: графики.
  "График снят у {n} ТП с {date}.": "{n} TP dan jadval {date} dan olib tashlandi.",
  "График назначен {n} ТП с {date}.": "{n} TP ga jadval {date} dan belgilandi.",
  "Разовое изменение на {date} сохранено у {n} ТП.": "{date} uchun bir martalik o'zgarish {n} TP da saqlandi.",
  "Выбрать всех в списке ({n})": "Ro'yxatdagilarning barchasini tanlash ({n})",
  "Что назначить": "Nimani belgilash",
  "График с даты": "Sanadan jadval",
  "Разово на дату": "Sanaga bir martalik",
  "Назначение": "Belgilash",
  "Назначить выбранным ({n})": "Tanlanganlarga belgilash ({n})",
  "Разовое изменение заменяет график только на эту дату. Прежнее разовое изменение на ту же дату снимается и остаётся в истории.":
    "Bir martalik o'zgarish jadvalni faqat shu sanada almashtiradi. Shu sanadagi avvalgi bir martalik o'zgarish olib tashlanadi va tarixda qoladi.",
  "Сохранить время выбранным ({n})": "Tanlanganlarga vaqtni saqlash ({n})",
  "Сделать выходным выбранным ({n})": "Tanlanganlarga dam olish kuni qilish ({n})",

  // Руководитель: настройки.
  "Настройки меняет пользователь с правом «Графики работы ТП» и охватом «вся организация».":
    "Sozlamalarni «TP ish jadvallari» huquqi va «butun tashkilot» qamroviga ega foydalanuvchi o'zgartiradi.",
  "Допуск опоздания": "Kechikishga ruxsat",
  "Допуск раннего ухода": "Erta ketishga ruxsat",
  "Переработка от": "Qo'shimcha ish — kamida",
  "Праздники — выходные": "Bayramlar — dam olish kunlari",
  "Дни из справочника праздников OneBase («Настройки → Telegram → Отчёты → Дневной план») считаются выходными у всех ТП, если на дату нет разового изменения.":
    "OneBase bayramlar ma'lumotnomasidagi kunlar («Sozlamalar → Telegram → Hisobotlar → Kunlik reja») barcha TP uchun dam olish kuni hisoblanadi, agar sanada bir martalik o'zgarish bo'lmasa.",
  "Руководителю: ТП не начал рабочий день вовремя": "Rahbarga: TP ish kunini o'z vaqtida boshlamadi",
  "Руководителю: ТП завершил день раньше": "Rahbarga: TP kunni erta yakunladi",
  "ТП: напомнить до начала смены": "TP: smena boshlanishidan oldin eslatish",
  "0 — не напоминать. Напоминание приходит ТП с учётной записью в OneBase.": "0 — eslatmaslik. Eslatma OneBase'da hisob qaydnomasi bor TP ga keladi.",
  "ТП: напомнить до окончания смены": "TP: smena tugashidan oldin eslatish",
  "Изменено {date}": "{date} da o'zgartirilgan",

  // Окно пользователя: ТП для роли «Торговый представитель».
  "ТП в Linko": "Linko'dagi TP",
  "В разделе «Продажи» пользователь видит только этого ТП и отмечает начало и окончание своего рабочего дня («Продажи → Рабочее время»).":
    "«Savdo» bo'limida foydalanuvchi faqat shu TP ni ko'radi va o'z ish kunining boshlanishi va tugashini belgilaydi («Savdo → Ish vaqti»).",
  "ТП нет — они появляются после синхронизации с Linko.": "TP yo'q — ular Linko bilan sinxronlashdan keyin paydo bo'ladi.",
  "Найти ТП по имени или ID": "TP ni ismi yoki ID bo'yicha topish",
  "Выбран: {name}": "Tanlangan: {name}",
  "ТП не выбран": "TP tanlanmagan",
  "Выберите ТП в Linko.": "Linko'dagi TP ni tanlang.",

  // Тексты сервера: ошибки (длинные шаблоны — раньше коротких).
  "Окончание должно быть позже начала рабочего дня.": "Tugash ish kuni boshlanishidan keyin bo'lishi kerak.",
  "Отмечать начало и окончание дня может только торговый представитель — сам за себя.": "Kun boshlanishi va tugashini faqat savdo vakilining o'zi belgilay oladi.",
  "Вы не закреплены за торговым представителем Linko — «Мой рабочий график» только у ТП.":
    "Siz Linko savdo vakiliga biriktirilmagansiz — «Mening ish jadvalim» faqat TP uchun.",
  "Выберите ТП.": "TP ni tanlang.",
  "Дата начала графика — не дальше года от сегодня.": "Jadval boshlanish sanasi — bugundan bir yildan uzoq emas.",
  "Дата — не дальше года от сегодня.": "Sana — bugundan bir yildan uzoq emas.",
  "Дата — не дальше двух месяцев вперёд и двух лет назад.": "Sana — ikki oy oldinga va ikki yil orqaga qadar.",
  "{what} — от {min} до {max} минут.": "{what} — {min} dan {max} daqiqagacha.",
  "Порог переработки": "Qo'shimcha ish chegarasi",
  "Напоминание до начала смены": "Smena boshlanishidan oldin eslatma",
  "Напоминание до окончания смены": "Smena tugashidan oldin eslatma",
  "В графике нет ни одного рабочего дня — для «без графика» снимите график.": "Jadvalda birorta ish kuni yo'q — «jadvalsiz» uchun jadvalni olib tashlang.",
  "Вид отметки — start или end.": "Belgi turi — start yoki end.",
  "Время «{value}» — в формате ЧЧ:ММ.": "«{value}» vaqti — SS:DD formatida.",
  "Время отметки ещё не наступило.": "Belgi vaqti hali kelmagan.",
  "Изменение не найдено.": "O'zgarish topilmadi.",
  "Исправить можно только прошедший или сегодняшний день.": "Faqat o'tgan yoki bugungi kunni tuzatish mumkin.",
  "Исправлено: {reason}": "Tuzatildi: {reason}",
  "Начало периода позже конца.": "Davr boshlanishi tugashidan keyin.",
  "Не больше 500 ТП за раз.": "Bir martada 500 TP dan ko'p emas.",
  "Окончание смены должно быть позже начала (смены через полночь не поддерживаются).":
    "Smena tugashi boshlanishidan keyin bo'lishi kerak (yarim tundan o'tadigan smenalar qo'llab-quvvatlanmaydi).",
  "Перерыв должен быть внутри смены, и его окончание — позже начала.": "Tanaffus smena ichida bo'lishi, uning tugashi esa boshlanishidan keyin bo'lishi kerak.",
  "Период — не длиннее {days} дней.": "Davr — {days} kundan uzun emas.",
  "Сначала отмените или исправьте окончание дня.": "Avval kun tugashini bekor qiling yoki tuzating.",
  "ТП {id} не найден.": "TP {id} topilmadi.",
  "Укажите время.": "Vaqtni kiriting.",
  "Укажите все 7 дней недели.": "Haftaning barcha 7 kunini kiriting.",
  "Укажите и начало, и окончание перерыва — или ни одного.": "Tanaffusning boshlanishi va tugashini kiriting — yoki hech birini.",
  "Укажите начало и окончание смены.": "Smena boshlanishi va tugashini kiriting.",
  "Укажите причину исправления.": "Tuzatish sababini kiriting.",
  "Укажите причину отмены.": "Bekor qilish sababini kiriting.",

  // Тексты сервера: уведомления.
  "Смена начинается в {time}": "Smena {time} da boshlanadi",
  "Смена заканчивается в {time}": "Smena {time} da tugaydi",
  "Не начал рабочий день: {name}": "Ish kunini boshlamadi: {name}",
  "{region}. Смена с {start}, опаздывает {n} мин.": "{region}. Smena {start} dan, {n} daqiqa kechikmoqda.",
  "Ранний уход: {name}": "Erta ketish: {name}",

  // Без кнопок: начало и окончание дня — визиты Linko (17.12).
  "Начало дня — первый визит в Linko, окончание — последний визит (после конца смены).":
    "Kun boshlanishi — Linko'dagi birinchi tashrif, tugashi — oxirgi tashrif (smena tugagandan keyin).",
  "Начало дня — первый визит в Linko, окончание — последний визит (после конца смены). Исправление руководителя сильнее визита.":
    "Kun boshlanishi — Linko'dagi birinchi tashrif, tugashi — oxirgi tashrif (smena tugagandan keyin). Rahbar tuzatishi tashrifdan ustun.",
  "Отработанных дней за период нет.": "Davr mobaynida ishlangan kunlar yo'q.",
  "Исправления": "Tuzatishlar",
  "Исправлений за период нет — начало и окончание дня взяты из визитов Linko.":
    "Davr mobaynida tuzatishlar yo'q — kun boshlanishi va tugashi Linko tashriflaridan olingan.",
  "Причина отмены исправления": "Tuzatishni bekor qilish sababi",
  "Исправление отменено — день снова по визитам Linko.": "Tuzatish bekor qilindi — kun yana Linko tashriflari bo'yicha.",
  "Исправление сохранено — оно сильнее визита Linko.": "Tuzatish saqlandi — u Linko tashrifidan ustun.",
  "За период нет ТП с графиком или визитами.": "Davr mobaynida jadvali yoki tashriflari bor TP yo'q.",
  "Время — по Ташкенту. Опоздание, ранний уход, переработка и отработанное время считает сервер по графику и визитам Linko.":
    "Vaqt — Toshkent bo'yicha. Kechikish, erta ketish, qo'shimcha ish va ishlangan vaqtni server jadval va Linko tashriflari bo'yicha hisoblaydi.",
  "Первый визит позже начала смены больше чем на столько — опоздание.": "Birinchi tashrif smena boshlanishidan shuncha vaqtdan ko'proq kech bo'lsa — kechikish.",
  "Последний визит раньше конца смены больше чем на столько — ранний уход.": "Oxirgi tashrif smena tugashidan shuncha vaqtdan ko'proq oldin bo'lsa — erta ketish.",
  "Последний визит позже конца смены не меньше чем на столько — переработка.": "Oxirgi tashrif smena tugashidan kamida shuncha vaqt keyin bo'lsa — qo'shimcha ish.",
  "РМ и супервайзеру, в чей охват входит ТП, — один раз за день: после допуска опоздания визитов в Linko нет.":
    "TP qamrovidagi RM va supervayzerga — kuniga bir marta: kechikishga ruxsatdan keyin Linko'da tashriflar yo'q.",
  "Последний визит раньше конца смены с учётом допуска — приходит после конца смены, когда визиты загружены.":
    "Oxirgi tashrif ruxsatni hisobga olganda smena tugashidan oldin — smena tugagach, tashriflar yuklanganda keladi.",
  "0 — не напоминать. Только если у ТП уже есть визиты за день.": "0 — eslatmaslik. Faqat TP da shu kun tashriflari bo'lsa.",
  "Торговый представитель: свой ТП Linko (выбирается в окне пользователя) — в «Продажах» только свои продажи, план и KPI; «Мой рабочий график» — начало и окончание дня по первому и последнему визиту Linko.":
    "Savdo vakili: o'z Linko TP (foydalanuvchi oynasida tanlanadi) — «Savdo»da faqat o'z savdosi, rejasi va KPI; «Mening ish jadvalim» — kun boshlanishi va tugashi Linko'dagi birinchi va oxirgi tashrif bo'yicha.",
  "Окончание должно быть позже начала рабочего дня — первого визита в Linko в {time}.":
    "Tugash ish kuni boshlanishidan — Linko'dagi birinchi tashrifdan ({time}) keyin bo'lishi kerak.",
  "Исправление не найдено.": "Tuzatish topilmadi.",
  "Начало дня засчитается по первому визиту в Linko.": "Kun boshlanishi Linko'dagi birinchi tashrif bo'yicha hisoblanadi.",
  "Окончание дня засчитается по последнему визиту в Linko.": "Kun tugashi Linko'dagi oxirgi tashrif bo'yicha hisoblanadi.",
  "{region}. Последний визит в {end}, смена до {plan} — раньше на {n} мин.": "{region}. Oxirgi tashrif {end} da, smena {plan} gacha — {n} daqiqa oldin.",

  // Проверки исправлений и охвата (18.12).
  "Начало должно быть раньше последнего визита в Linko в {time}.": "Boshlanish Linko'dagi oxirgi tashrifdan ({time}) oldin bo'lishi kerak.",
  "Визитов Linko за этот день нет — сначала исправьте начало рабочего дня.":
    "Bu kun uchun Linko'da tashriflar yo'q — avval ish kuni boshlanishini tuzating.",
  "Исправить можно день не раньше года назад.": "Faqat bir yildan oldin bo'lmagan kunni tuzatish mumkin.",
  "Период — не раньше трёх лет назад и не дальше года вперёд.": "Davr — uch yildan oldin emas va bir yildan keyin emas.",
  "Свой график и свои отметки меняет вышестоящий руководитель.": "O'z jadvalingiz va belgilaringizni yuqori turuvchi rahbar o'zgartiradi.",
};

export default salesWorkTime;
