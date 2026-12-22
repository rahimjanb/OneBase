import type { Dict } from "../core";

/**
 * HR → «Оргструктура» → «Численность по регионам»: план и факт ТП и СВР, нехватка, ввод факта РМ; СВР в «Оргструктуре» (итоги, панель
 * региона, окно правки, история) и тексты сервера. Длинный шаблон стоит раньше короткого с тем же началом.
 */
const dict: Dict = {
  // ---------- Страница и меню ----------
  "Численность по регионам · HR · OneBase": "Hududlar bo'yicha xodimlar soni · HR · OneBase",
  "Численность по регионам": "Hududlar bo'yicha xodimlar soni",
  "Численность": "Xodimlar soni",
  "план и факт ТП и СВР, нехватка по регионам": "SA va SVR rejasi va fakti, hududlar bo'yicha yetishmovchilik",
  "план и факт ТП и СВР, нехватка": "SA va SVR rejasi va fakti, yetishmovchilik",
  "План и факт ТП и СВР по всем регионам · нехватка и общий итог": "Barcha hududlar bo'yicha SA va SVR rejasi va fakti · yetishmovchilik va umumiy jami",
  "Ваши регионы: сколько ТП и СВР работает сейчас и сколько не хватает до плана":
    "Sizning hududlaringiz: hozir qancha SA va SVR ishlayapti va rejagacha qanchasi yetishmayapti",
  "План — норматив «Штата и норматива»: ТП (кондитерка и Twizos) и СВР участка. Факт вводят региональные менеджеры своих регионов и HR. Нехватка = план − факт.":
    "Reja — «Shtat va normativ» normativi: uchastkaning SA (qandolat va Twizos) va SVR. Faktni hududiy menejerlar o'z hududlari uchun va HR kiritadi. Yetishmovchilik = reja − fakt.",
  "Введите, сколько ТП и СВР сейчас работает в ваших регионах. План задаёт HR. Нехватка = план − факт.":
    "Hududlaringizda hozir qancha SA va SVR ishlayotganini kiriting. Rejani HR belgilaydi. Yetishmovchilik = reja − fakt.",

  // ---------- Плитки итога ----------
  "ТП по плану": "Reja bo'yicha SA",
  "ТП по факту": "Fakt bo'yicha SA",
  "Не хватает ТП": "SA yetishmaydi",
  "открытых вакансий: {n}": "ochiq vakansiyalar: {n}",
  "СВР по плану": "Reja bo'yicha SVR",
  "СВР по факту": "Fakt bo'yicha SVR",
  "Не хватает СВР": "SVR yetishmaydi",
  "Регионов с нехваткой": "Yetishmovchilik bor hududlar",
  "из {n}": "{n} tadan",

  // ---------- Фильтры, поиск, сортировка ----------
  "С нехваткой ТП": "SA yetishmaydigan",
  "С нехваткой СВР": "SVR yetishmaydigan",
  "Фильтр": "Filtr",
  "Найти регион": "Hududni topish",
  "По PM": "PM bo'yicha",
  "По нехватке": "Yetishmovchilik bo'yicha",
  "В оргструктуре пока нет регионов.": "Tashkiliy tuzilmada hozircha hududlar yo'q.",
  "Регионов не найдено — измените фильтр или поиск.": "Hududlar topilmadi — filtr yoki qidiruvni o'zgartiring.",

  // ---------- Таблица и карточки ----------
  "Торговые представители (ТП)": "Savdo agentlari (SA)",
  "Супервайзеры (СВР)": "Supervayzerlar (SVR)",
  "Факт обновлён": "Fakt yangilangan",
  "Нехватка": "Yetishmovchilik",
  "План ТП": "SA rejasi",
  "Факт ТП": "SA fakti",
  "План СВР": "SVR rejasi",
  "Факт СВР": "SVR fakti",
  "Не хватает до плана": "Rejagacha yetishmaydi",
  "Сверх плана": "Rejadan ortiq",
  "факт не вводили": "fakt kiritilmagan",
  "Филиалы Linko: {list}": "Linko filiallari: {list}",
  "Linko: {n} активный ТП": "Linko: {n} ta faol SA",
  "Linko: {n} активных ТП": "Linko: {n} ta faol SA",
  "СВР не назначен": "SVR tayinlanmagan",
  "показано {n} из {all}": "{all} tadan {n} tasi ko'rsatilgan",
  "Введите целое число от 0 до 999.": "0 dan 999 gacha butun son kiriting.",

  // ---------- «Оргструктура»: итоги, панель региона, окно правки, история ----------
  "СВР: факт / план": "SVR: fakt / reja",
  "не хватает {n}": "{n} ta yetishmaydi",
  "СВР: {filled} из {plan}": "SVR: {plan} tadan {filled} ta",
  "Факт численности обновлён {date}": "Xodimlar soni fakti yangilangan: {date}",
  "План ТП {from} → {to}": "SA rejasi {from} → {to}",
  "Факт ТП {from} → {to}": "SA fakti {from} → {to}",
  "План СВР {from} → {to}": "SVR rejasi {from} → {to}",
  "Факт СВР {from} → {to}": "SVR fakti {from} → {to}",
  "Норматив ТП кондитерки {from} → {to}": "Qandolat SA normativi {from} → {to}",
  "Норматив ТП Twizos {from} → {to}": "Twizos SA normativi {from} → {to}",
  "Открыты ставки · {role}: {codes}": "Shtat birliklari ochildi · {role}: {codes}",
  "Ставки ТП региона": "Hududning SA shtat birliklari",
  "Факт ТП и СВР вводят и региональные менеджеры — в «Численности по регионам».":
    "SA va SVR faktini hududiy menejerlar ham kiritadi — «Hududlar bo'yicha xodimlar soni»da.",

  // ---------- Тексты сервера ----------
  "Численность по регионам видят HR и региональные менеджеры своих регионов.":
    "Hududlar bo'yicha xodimlar sonini HR va o'z hududlarining hududiy menejerlari ko'radi.",
  "Регион оргструктуры не найден.": "Tashkiliy tuzilma hududi topilmadi.",
  "Численность вводится только для региона.": "Xodimlar soni faqat hudud uchun kiritiladi.",
  "Это не ваш регион: факт численности вводит РМ региона или HR.": "Bu sizning hududingiz emas: xodimlar soni faktini hudud RMi yoki HR kiritadi.",
  "План численности меняет HR — РМ вводит только факт.": "Xodimlar soni rejasini HR o'zgartiradi — RM faqat faktni kiritadi.",
  "Укажите факт ТП или СВР.": "SA yoki SVR faktini kiriting.",
  "Факт ТП — целое число от 0 до {max}.": "SA fakti — 0 dan {max} gacha butun son.",
  "Факт СВР — целое число от 0 до {max}.": "SVR fakti — 0 dan {max} gacha butun son.",
  "План ТП — целое число от 0 до {max}.": "SA rejasi — 0 dan {max} gacha butun son.",
  "План СВР — целое число от 0 до {max}.": "SVR rejasi — 0 dan {max} gacha butun son.",
  "План СВР — от 0 до {max}.": "SVR rejasi — 0 dan {max} gacha.",
  "Факт СВР — от 0 до {max}.": "SVR fakti — 0 dan {max} gacha.",
  "План и факт СВР — только у региона.": "SVR rejasi va fakti — faqat hududda.",
};

export default dict;
