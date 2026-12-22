import type { Dict } from "../core";

/**
 * «Мой отдел» (руководитель подразделения) и HR → «Заявки на увольнение»: экран, формы заявок, вакансии, история, тексты сервера (ошибки и
 * уведомления). Длинный шаблон стоит раньше короткого с тем же началом.
 */
const dict: Dict = {
  // ---------- Экран ----------
  "Мой отдел · OneBase": "Mening bo'limim · OneBase",
  "Мой отдел": "Mening bo'limim",
  "люди, смены, задания и кадровые заявки": "xodimlar, smenalar, topshiriqlar va kadrlar arizalari",
  "Статистика": "Statistika",
  "Кадровые заявки": "Kadrlar arizalari",
  "Людей в отделе": "Bo'limdagi xodimlar",
  "На месте сегодня": "Bugun ishda",
  "Открытые вакансии": "Ochiq vakansiyalar",
  "Заявки у HR": "HR'dagi arizalar",
  "нужно людей: {n}": "kerakli xodimlar: {n}",

  // ---------- Сотрудники ----------
  "К отделу не привязаны подразделения Verifix: явки и графиков нет, в списке — пользователи OneBase отдела.":
    "Bo'limga Verifix bo'linmalari biriktirilmagan: davomat va grafiklar yo'q, ro'yxatda — bo'limning OneBase foydalanuvchilari.",
  "В отделе пока никого нет.": "Bo'limda hozircha hech kim yo'q.",
  "Verifix и OneBase": "Verifix va OneBase",
  "заявка на увольнение № {n}": "ishdan bo'shatish arizasi № {n}",
  "Должности": "Lavozimlar",
  "Без должности": "Lavozimsiz",
  "Заявка на увольнение": "Ishdan bo'shatish arizasi",

  // ---------- Смены и задания ----------
  "Графики работы": "Ish grafiklari",
  "У сотрудников нет графиков в Verifix.": "Xodimlarning Verifix'da grafiklari yo'q.",
  "Графики приходят из Verifix — подразделения к отделу не привязаны.": "Grafiklar Verifix'dan keladi — bo'linmalar bo'limga biriktirilmagan.",
  "Сменные отчёты за 14 дней": "14 kunlik smena hisobotlari",
  "Сменных отчётов по заданиям отдела за 14 дней нет.": "Bo'lim topshiriqlari bo'yicha 14 kunda smena hisobotlari yo'q.",
  "Ждёт утверждения": "Tasdiqlanishini kutmoqda",
  "Производственные задания": "Ishlab chiqarish topshiriqlari",
  "Открытых заданий на выпуск и заданий за 14 дней нет.": "Ochiq ishlab chiqarish topshiriqlari va 14 kunlik topshiriqlar yo'q.",
  "Открытых задач у отдела нет.": "Bo'limda ochiq vazifalar yo'q.",

  // ---------- Статистика ----------
  "Явка сегодня, {date}": "Bugungi davomat, {date}",
  "Явка считается по Verifix — подразделения к отделу не привязаны.": "Davomat Verifix bo'yicha hisoblanadi — bo'linmalar bo'limga biriktirilmagan.",
  "На месте вовремя": "O'z vaqtida ishda",
  "Ещё не пришли": "Hali kelmagan",
  "Ещё не пришёл": "Hali kelmadi",
  "Нет на работе": "Ishda yo'q",
  "Отпуск / больничный": "Ta'til / kasallik",
  "Выходной, нет графика или нет данных": "Dam olish, grafik yoki ma'lumot yo'q",
  "Кадры": "Kadrlar",
  "Нужно людей по вакансиям": "Vakansiyalar bo'yicha kerakli xodimlar",
  "Заявки ждут решения HR": "Arizalar HR qarorini kutmoqda",
  "Заявок на увольнение за всё время": "Jami ishdan bo'shatish arizalari",
  "Открытые задачи": "Ochiq vazifalar",
  "Открытые задания на выпуск": "Ochiq ishlab chiqarish topshiriqlari",
  "Сменных отчётов на этой неделе": "Shu haftadagi smena hisobotlari",
  "Утверждено смен за 14 дней": "14 kunda tasdiqlangan smenalar",

  // ---------- Кадровые заявки и вакансии ----------
  "Заявка на вакансию": "Vakansiyaga ariza",
  "Вакансии отдела": "Bo'lim vakansiyalari",
  "Вакансий нет. Заявка на вакансию уходит в HR — после одобрения здесь появится вакансия.":
    "Vakansiyalar yo'q. Vakansiyaga ariza HR'ga yuboriladi — tasdiqlangach, vakansiya shu yerda paydo bo'ladi.",
  "кандидатов в работе: {n}": "ishdagi nomzodlar: {n}",
  "нужно: {n}": "kerak: {n}",
  "рекрутер": "rekruter",
  "Закрыть вакансию": "Vakansiyani yopish",
  "Почему закрываете (обязательно)": "Nega yopyapsiz (majburiy)",
  "Отклики кандидатов по вакансии будут закрыты. Открыть её снова сможет только HR.":
    "Vakansiya bo'yicha nomzodlar javoblari yopiladi. Uni qayta faqat HR ocha oladi.",
  "Черновик у HR": "HR'da qoralama",
  "Замена": "Almashtirish",
  "Увольнение": "Ishdan bo'shatish",
  "желаемая дата": "istalgan sana",
  "заявка на замену № {n}": "almashtirish arizasi № {n}",
  "Ответ HR": "HR javobi",
  "Согласование HR не увольняет сотрудника: увольнение оформляет HR в кадровой системе.":
    "HR roziligi xodimni ishdan bo'shatmaydi: bo'shatishni HR kadrlar tizimida rasmiylashtiradi.",
  "История ({n})": "Tarix ({n})",
  "Подана": "Topshirildi",
  "У HR в работе": "HR ko'rib chiqmoqda",
  "HR взял в работу": "HR ishga oldi",
  "Возобновлена": "Qayta boshlandi",
  "Приостановлена": "To'xtatildi",

  // ---------- Формы ----------
  "Новая ставка, рост объёма, второй цех…": "Yangi shtat, hajm o'sishi, ikkinchi sex…",
  "Выберите причину": "Sababni tanlang",
  "Причина увольнения": "Ishdan bo'shatish sababi",
  "Желаемая дата увольнения": "Istalgan bo'shatish sanasi",
  "Когда нужен новый сотрудник": "Yangi xodim qachon kerak",
  "Подробнее о причине": "Sabab haqida batafsil",
  "Причина замены": "Almashtirish sababi",
  "Требования к новому сотруднику": "Yangi xodimga talablar",
  "Нужна замена — подать заявку на замену вместе с этой": "Almashtirish kerak — shu ariza bilan birga almashtirish arizasini topshirish",
  "Заявка уходит в HR на рассмотрение. Сотрудник не увольняется автоматически: решение и оформление — за HR.":
    "Ariza HR ko'rib chiqishiga yuboriladi. Xodim avtomatik ishdan bo'shatilmaydi: qaror va rasmiylashtirish — HR zimmasida.",
  "По собственному желанию": "O'z xohishiga ko'ra",
  "По соглашению сторон": "Tomonlar kelishuviga ko'ra",
  "Не справляется с работой": "Ishni uddalay olmayapti",
  "Нарушение дисциплины": "Intizomni buzish",
  "Сокращение": "Shtat qisqarishi",

  // ---------- HR → «Заявки на увольнение» ----------
  "Заявки на увольнение · HR · OneBase": "Ishdan bo'shatish arizalari · HR · OneBase",
  "Заявки на увольнение": "Ishdan bo'shatish arizalari",
  "Увольнения": "Bo'shatishlar",
  "Заявки руководителей отделов: взять в работу, согласовать или отклонить с причиной":
    "Bo'lim rahbarlari arizalari: ishga olish, rozilik berish yoki sabab bilan rad etish",
  "заявки руководителей: в работу, согласовать, отклонить": "rahbarlar arizalari: ishga olish, rozilik, rad etish",
  "Заявок нет.": "Arizalar yo'q.",
  "рассматривает": "ko'rib chiqmoqda",
  "уволен в Verifix": "Verifix'da bo'shatilgan",
  "Согласование не увольняет сотрудника: увольнение оформляется в кадровой системе.":
    "Rozilik xodimni ishdan bo'shatmaydi: bo'shatish kadrlar tizimida rasmiylashtiriladi.",

  // ---------- Тексты сервера: ошибки ----------
  "«Мой отдел» открывает руководитель подразделения или администратор.": "«Mening bo'limim»ni bo'linma rahbari yoki administrator ochadi.",
  "Администратор видит все отделы.": "Administrator barcha bo'limlarni ko'radi.",
  "Не назначены.": "Tayinlanmagan.",
  "Назначить в «Настройки → Отделы»": "«Sozlamalar → Bo'limlar»da tayinlash",
  "Назначает администратор в «Настройки → Отделы».": "Administrator «Sozlamalar → Bo'limlar»da tayinlaydi.",
  "Отдел не найден среди ваших.": "Bo'lim sizning bo'limlaringiz orasida topilmadi.",
  "Сотрудник не найден в отделе — обновите страницу.": "Xodim bo'limda topilmadi — sahifani yangilang.",
  "Заявку на себя подать нельзя.": "O'zingizga ariza topshirib bo'lmaydi.",
  "Выберите сотрудника.": "Xodimni tanlang.",
  "Выберите причину увольнения.": "Ishdan bo'shatish sababini tanlang.",
  "Опишите причину увольнения.": "Ishdan bo'shatish sababini yozing.",
  "Желаемая дата увольнения — не в прошлом.": "Istalgan bo'shatish sanasi o'tgan kun bo'lmasin.",
  "На этого сотрудника уже есть заявка на увольнение: № {n}.": "Bu xodimga ishdan bo'shatish arizasi allaqachon bor: № {n}.",
  "Укажите причину замены.": "Almashtirish sababini kiriting.",
  "Дата «когда нужен» — не в прошлом.": "«Qachon kerak» sanasi o'tgan kun bo'lmasin.",
  "Заявки на увольнение видят HR и руководители отделов.": "Ishdan bo'shatish arizalarini HR va bo'lim rahbarlari ko'radi.",
  "Решение по заявке на увольнение принимает HR (право «HR»).": "Ishdan bo'shatish arizasi bo'yicha qarorni HR qabul qiladi («HR» huquqi).",
  "Заявка уже в работе или по ней принято решение — обновите страницу.": "Ariza allaqachon ko'rib chiqilmoqda yoki qaror qabul qilingan — sahifani yangilang.",
  "Вакансия уже закрыта — открыть её снова может HR.": "Vakansiya allaqachon yopilgan — uni qayta HR ocha oladi.",
  "Возобновить можно только приостановленную вакансию; черновик публикует HR.":
    "Faqat to'xtatilgan vakansiyani qayta boshlash mumkin; qoralamani HR e'lon qiladi.",
  "Так изменить вакансию нельзя.": "Vakansiyani bunday o'zgartirib bo'lmaydi.",
  "Укажите, почему закрываете вакансию: отклики кандидатов будут закрыты.": "Vakansiyani nega yopayotganingizni yozing: nomzodlar javoblari yopiladi.",
  "Статус вакансии: Paused, Open или Closed.": "Vakansiya holati: Paused, Open yoki Closed.",

  // ---------- Тексты сервера: уведомления ----------
  "Заявка на увольнение № {n} взята в работу HR": "№ {n} ishdan bo'shatish arizasi HR tomonidan ishga olindi",
  "Заявка на увольнение № {n} согласована HR": "№ {n} ishdan bo'shatish arizasiga HR rozilik berdi",
  "Заявка на увольнение № {n} отклонена HR": "№ {n} ishdan bo'shatish arizasini HR rad etdi",
  "Заявка на увольнение № {n} отозвана": "№ {n} ishdan bo'shatish arizasi qaytarib olindi",
  "Заявка на увольнение № {n}: {name}": "Ishdan bo'shatish arizasi № {n}: {name}",
  "{name}. Увольнение оформляет HR.": "{name}. Bo'shatishni HR rasmiylashtiradi.",
  "{actor} приостановил вакансию {code}: {title}": "{actor} {code} vakansiyani to'xtatdi: {title}",
  "{actor} возобновил вакансию {code}: {title}": "{actor} {code} vakansiyani qayta boshladi: {title}",
  "{actor} закрыл вакансию {code}: {title}": "{actor} {code} vakansiyani yopdi: {title}",
  "Подбор снова идёт.": "Tanlov yana davom etmoqda.",
};

export default dict;
