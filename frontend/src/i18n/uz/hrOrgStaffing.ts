import type { Dict } from "../core";

/**
 * HR → «Оргструктура» → «Штат и норматив»: норматив СВР, ТП кондитерки и ТП Twizos по участкам, ставки штатки, «+ ставка», агенты по факту
 * из Linko, история норматива и тексты сервера. Длинный шаблон стоит раньше короткого с тем же началом.
 */
const dict: Dict = {
  // ---------- Страница и меню ----------
  "Штат и норматив · HR · OneBase": "Shtat va normativ · HR · OneBase",
  "Штат и норматив": "Shtat va normativ",
  "норматив и ставки штатки по участкам, ТП по факту": "uchastkalar bo'yicha normativ va shtat birliklari, amaldagi SA",
  "Норматив и ставки штатки по участкам · вакансии · ТП по факту из Linko":
    "Uchastkalar bo'yicha normativ va shtat birliklari · vakansiyalar · Linko bo'yicha amaldagi SA",
  "Ваши участки: норматив, ставки штатки и ТП по факту; новую ставку можно открыть здесь":
    "Sizning uchastkalaringiz: normativ, shtat birliklari va amaldagi SA; yangi shtat birligini shu yerda ochish mumkin",
  "Норматив — сколько людей должно быть на участке. Норматив ТП — это и «План ТП» «Численности по регионам», норматив СВР — «План СВР». Если ставок больше норматива, лишние вакансии снимаются: сначала новые, потом с конца штатки; занятые — «сверх норматива».":
    "Normativ — uchastkada nechta odam bo'lishi kerakligi. SA normativi — bu «Hududlar bo'yicha xodimlar soni»dagi «SA rejasi», SVR normativi — «SVR rejasi». Shtat birliklari normativdan ko'p bo'lsa, ortiqcha vakansiyalar olib tashlanadi: avval yangilari, keyin shtat jadvalining oxiridan; band birliklar — «normativdan ortiq».",
  "Норматив участков задаёт HR. Вы можете открыть новую ставку на своём участке — она появится в штатке как «Вакансия — новая».":
    "Uchastkalar normativini HR belgilaydi. Siz o'z uchastkangizda yangi shtat birligini ochishingiz mumkin — u shtat jadvalida «Vakansiya — yangi» bo'lib chiqadi.",

  // ---------- Плитки ----------
  "Норматив штата": "Shtat normativi",
  "СВР {svr} · ТП {tp}": "SVR {svr} · SA {tp}",
  "Ставок в штатке": "Shtatdagi birliklar",
  "снято по нормативу: {n}": "normativ bo'yicha olingan: {n}",
  "{pct}% норматива": "normativning {pct}%",
  "ТП по факту (Linko)": "Amaldagi SA (Linko)",
  "по штатке ТП: {n}": "shtat bo'yicha SA: {n}",
  "нет данных Linko": "Linko ma'lumotlari yo'q",
  "Не хватает ставок": "Shtat birliklari yetishmaydi",
  "до норматива": "normativgacha",

  // ---------- Фильтры и поиск ----------
  "Сверх норматива": "Normativdan ortiq",
  "Найти участок или дилера": "Uchastka yoki dilerni topish",
  "В оргструктуре пока нет участков (регионов).": "Tashkiliy tuzilmada hozircha uchastkalar (hududlar) yo'q.",
  "Участков не найдено — измените фильтр или поиск.": "Uchastkalar topilmadi — filtr yoki qidiruvni o'zgartiring.",

  // ---------- «+ ставка» ----------
  "Открыть новую ставку": "Yangi shtat birligini ochish",
  "Территория / районы": "Hudud / tumanlar",
  "Необязательно": "Majburiy emas",
  "Открываем…": "Ochilmoqda…",
  "Открыть ставку": "Shtat birligini ochish",
  "{region}, {role}: норматив {norm} · ставок {slots} · нет ставки {gap}":
    "{region}, {role}: normativ {norm} · birliklar {slots} · birlik yo'q {gap}",
  "Сверх норматива: {over} из {n}. Такие ставки сразу будут «сняты по нормативу», пока HR не поднимет норматив участка.":
    "Normativdan ortiq: {n} tadan {over} ta. Bunday birliklar HR uchastka normativini oshirmaguncha darhol «normativ bo'yicha olinadi».",
  "Сколько ставок открыть — от 1 до 10.": "Nechta shtat birligi ochish — 1 dan 10 gacha.",
  "Открыта {n} ставка: {codes}": "{n} ta shtat birligi ochildi: {codes}",
  "Открыто {n} ставки: {codes}": "{n} ta shtat birligi ochildi: {codes}",
  "Открыто {n} ставок: {codes}": "{n} ta shtat birligi ochildi: {codes}",

  // ---------- Таблица и карточки ----------
  "Норматив по должностям": "Lavozimlar bo'yicha normativ",
  "Участок всего": "Uchastka jami",
  "Без PM": "PM'siz",
  "{n} участок": "{n} ta uchastka",
  "{n} участка": "{n} ta uchastka",
  "{n} участков": "{n} ta uchastka",
  "ТП кондитерка": "Qandolat SA",
  "ТП Twizos": "Twizos SA",
  "Норматив {role} — {region}": "Normativ {role} — {region}",
  "Норматив — целое число от 0 до 999.": "Normativ — 0 dan 999 gacha butun son.",
  "Норматив сохранён": "Normativ saqlandi",
  "ставок нет": "birliklar yo'q",
  "ставок {n}": "birliklar {n}",
  "занято {n}": "band {n}",
  "вак. {n}": "vak. {n}",
  "на замену {n}": "almashtirishga {n}",
  "нет ставки {n}": "birlik yo'q {n}",
  "снято по нормативу {n}": "normativ bo'yicha olingan {n}",
  "сверх норматива {n}": "normativdan ortiq {n}",
  "Дилер: {name}": "Diler: {name}",
  "Дилер не указан": "Diler ko'rsatilmagan",
  "Филиал Linko для участка не найден": "Uchastka uchun Linko filiali topilmadi",
  "нет филиала": "filial yo'q",
  "штат {n}": "shtat {n}",

  // ---------- Агенты по факту ----------
  "Агенты по факту — Linko": "Amaldagi agentlar — Linko",
  "Агенты с заказами за 30 дней ({from} – {to}), участок — по филиалу Linko, где у агента больше заказов. «В штатке» — код CRM ставки совпадает с агентом Linko.":
    "30 kun ichida buyurtmasi bor agentlar ({from} – {to}), uchastka — agentning buyurtmalari ko'proq bo'lgan Linko filiali bo'yicha. «Shtatda» — shtat birligining CRM kodi Linko agentiga mos keladi.",
  "Данных Linko нет — сравнить штатку с фактом сейчас нельзя.": "Linko ma'lumotlari yo'q — hozir shtat jadvalini fakt bilan solishtirib bo'lmaydi.",
  "Филиалы Linko не сопоставлены ни с одним показанным участком.": "Linko filiallari ko'rsatilgan birorta uchastka bilan moslashtirilmagan.",
  "по факту ТП {n}": "amalda SA {n}",
  "в штатке работают {n}": "shtat bo'yicha ishlaydi {n}",
  "не в штатке {n}": "shtatda yo'q {n}",
  "в штатке, но нет заказов {n}": "shtatda, lekin buyurtma yo'q {n}",
  "За 30 дней заказов агентов нет.": "30 kun ichida agentlarning buyurtmalari yo'q.",
  "Заказов 30 дн.": "Buyurtmalar 30 kun",
  "Кг 30 дн.": "Kg 30 kun",
  "Кг в месяце": "Oy davomida kg",
  "Последний заказ": "Oxirgi buyurtma",
  "В штатке": "Shtatda",
  "не активен в Linko": "Linko'da faol emas",
  "Должность Linko: {job}": "Linko lavozimi: {job}",
  "В штатке «работает», но заказов в Linko за 30 дней нет:": "Shtat bo'yicha «ishlaydi», lekin 30 kun ichida Linko'da buyurtma yo'q:",
  "без ФИО": "F.I.Sh.siz",
  "код CRM {n}": "CRM kodi {n}",

  // ---------- История ----------
  "История изменений норматива": "Normativ o'zgarishlari tarixi",

  // ---------- Тексты сервера ----------
  "Норматив штата меняет HR — РМ видит норматив своих участков и открывает новые ставки.":
    "Shtat normativini HR o'zgartiradi — RM o'z uchastkalari normativini ko'radi va yangi shtat birliklarini ochadi.",
  "Норматив — целое число от 0 до {max}.": "Normativ — 0 dan {max} gacha butun son.",
  "Сколько ставок открыть — от 1 до {max}.": "Nechta shtat birligi ochish — 1 dan {max} gacha.",
  "Территория / районы — не длиннее 300 символов.": "Hudud / tumanlar — 300 belgidan oshmasin.",
  "Это не ваш участок: ставку открывает РМ участка или HR.": "Bu sizning uchastkangiz emas: shtat birligini uchastka RMi yoki HR ochadi.",
  "Такой код ставки уже заняли — повторите.": "Bunday shtat birligi kodi band — qayta urinib ko'ring.",
  "Должность — СВР, ТП кондитерка или ТП Twizos.": "Lavozim — SVR, qandolat SA yoki Twizos SA.",
  "Участок оргструктуры не найден.": "Tashkiliy tuzilma uchastkasi topilmadi.",
  "Норматив и ставки — только у участка (региона) оргструктуры.": "Normativ va shtat birliklari — faqat tashkiliy tuzilma uchastkasida (hududida).",
  "У региона есть ставки штатки («Штат и норматив») — регион со ставками удалить нельзя.":
    "Hududda shtat birliklari bor («Shtat va normativ») — birliklari bor hududni o'chirib bo'lmaydi.",
  "У региона есть ставки штатки («Штат и норматив») — сделать его другим узлом нельзя.":
    "Hududda shtat birliklari bor («Shtat va normativ») — uni boshqa tugunga aylantirib bo'lmaydi.",
};

export default dict;
