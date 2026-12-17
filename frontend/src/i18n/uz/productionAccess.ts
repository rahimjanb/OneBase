import type { Dict } from "../core";

/**
 * Этап 11 «Разграничение прав»: роли «Мастер смены» и «Работник производства», сотрудники цеха в «Цехах», отказы по цеху и по смене.
 * Подключён до словаря плана — короткие шаблоны плана и смен («Смена {n}», «План {…}») не перехватывают эти тексты.
 */
const dict: Dict = {
  // ---------- Роли ----------
  "Работник производства": "Ishlab chiqarish ishchisi",
  "Начальник производства": "Ishlab chiqarish boshlig'i",
  "Оператор производства": "Ishlab chiqarish operatori",
  "Мастер смены: план своего цеха (просмотр, деление дня по сменам, предложения изменений), открытие смены с составом и явкой, ввод и закрытие своих смен, испарение, отходы и простои смены; задания своего цеха — просмотр. Цех — «Настройки → Отделы → Производство → Цехи»; консультант, файлы.":
    "Smena ustasi: o'z sexi rejasi (ko'rish, kunni smenalarga bo'lish, o'zgartirish takliflari), smenani tarkib va davomat bilan ochish, o'z smenalarini kiritish va yopish, smenaning bug'lanishi, chiqindilari va to'xtashlari; o'z sexi topshiriqlari — ko'rish. Sex — «Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar»; maslahatchi, fayllar.",
  // Прежнее описание роли (17.12, до «Настроек производства»): описания ролей в базе сидер не обновляет.
  "Мастер смены: план своего цеха (просмотр, деление дня по сменам, предложения изменений), открытие смены с составом и явкой, ввод и закрытие своих смен, испарение, отходы и простои смены; задания своего цеха — просмотр. Цех — «Производство → План → Цеха»; консультант, файлы.":
    "Smena ustasi: o'z sexi rejasi (ko'rish, kunni smenalarga bo'lish, o'zgartirish takliflari), smenani tarkib va davomat bilan ochish, o'z smenalarini kiritish va yopish, smenaning bug'lanishi, chiqindilari va to'xtashlari; o'z sexi topshiriqlari — ko'rish. Sex — «Ishlab chiqarish → Reja → Sexlar»; maslahatchi, fayllar.",
  "Работник производства: свои смены (где он в составе) и план и смены своего цеха (цех — «Настройки → Отделы → Производство → Цехи») — только просмотр; свои задачи, консультант, файлы.":
    "Ishlab chiqarish ishchisi: o'z smenalari (tarkibida bo'lgan) hamda o'z sexining rejasi va smenalari (sex — «Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar») — faqat ko'rish; o'z vazifalari, maslahatchi, fayllar.",
  // Прежнее описание роли (17.12, до «Настроек производства»): описания ролей в базе сидер не обновляет.
  "Работник производства: свои смены (где он в составе) и план и смены своего цеха (цех — «Производство → План → Цеха») — только просмотр; свои задачи, консультант, файлы.":
    "Ishlab chiqarish ishchisi: o'z smenalari (tarkibida bo'lgan) hamda o'z sexining rejasi va smenalari (sex — «Ishlab chiqarish → Reja → Sexlar») — faqat ko'rish; o'z vazifalari, maslahatchi, fayllar.",
  "Начальник производства: недельный и дневной план цехов (составить, утвердить, корректировать), предложения мастеров, задания на выпуск и смены; рецептуры и расход сырья — просмотр; консультант, файлы.":
    "Ishlab chiqarish boshlig'i: sexlarning haftalik va kunlik rejasi (tuzish, tasdiqlash, tuzatish), ustalar takliflari, ishlab chiqarish topshiriqlari va smenalar; retsepturalar va xomashyo sarfi — ko'rish; maslahatchi, fayllar.",
  "Ввод сменных отчётов производства: фактические замесы, выпечка, брак по этапам, упаковка, закрытие смены; рецептуры и задания — просмотр; консультант, файлы.":
    "Ishlab chiqarish smena hisobotlarini kiritish: haqiqiy qorishmalar, pishirish, bosqichlar bo'yicha brak, qadoqlash, smenani yopish; retsepturalar va topshiriqlar — ko'rish; maslahatchi, fayllar.",

  // ---------- Цеха: сотрудники цеха ----------
  "Сотрудники цеха": "Sex xodimlari",
  "Закреплённые за цехом видят и работают только в своих цехах: план, смены, задания, качество, отходы.":
    "Sexga biriktirilganlar faqat o'z sexlarini ko'radi va faqat ularda ishlaydi: reja, smenalar, topshiriqlar, sifat, chiqindilar.",
  "не закреплены": "biriktirilmagan",
  "+ сотрудник": "+ xodim",
  "Закрепить сотрудника за цехом": "Xodimni sexga biriktirish",
  "Человек уже мастер этого цеха — сотрудником цеха его не добавляют.": "Bu odam allaqachon shu sex ustasi — uni sex xodimi sifatida qo'shilmaydi.",
  "Сотрудник цеха — действующий пользователь OneBase.": "Sex xodimi — OneBase'ning faol foydalanuvchisi.",
  "В цехе — до {n} закреплённых сотрудников.": "Sexda — {n} tagacha biriktirilgan xodim.",

  // ---------- Отказы по цеху и смене ----------
  "Это задание другого цеха: вы закреплены за своими цехами («Настройки → Отделы → Производство → Цехи») и работаете только в них.":
    "Bu boshqa sex topshirig'i: siz o'z sexlaringizga biriktirilgansiz («Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar») va faqat ularda ishlaysiz.",
  "Это смена другого цеха: вы закреплены за своими цехами («Настройки → Отделы → Производство → Цехи») и работаете только в них.":
    "Bu boshqa sex smenasi: siz o'z sexlaringizga biriktirilgansiz («Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar») va faqat ularda ishlaysiz.",
  "Смену утверждает мастер своего цеха или начальник производства.": "Smenani o'z sexining ustasi yoki ishlab chiqarish boshlig'i tasdiqlaydi.",
  "Вернуть смену может мастер своего цеха или начальник производства.": "Smenani o'z sexining ustasi yoki ishlab chiqarish boshlig'i qaytara oladi.",
};

export default dict;
