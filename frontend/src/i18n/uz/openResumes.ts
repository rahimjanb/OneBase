import type { Dict } from "../core";

/**
 * HR → «Подбор» → «Открытые резюме» (21.12.2026): поиск по резюме в базе OneBase и в HeadHunter, «Сохранённые», «Комментарий» к кандидату,
 * район, «Первичный звонок пройден» в карточке HH; тексты сервера этих экранов.
 */
const dict: Dict = {
  // Страница и кнопка раздела
  "Открытые резюме · Подбор · OneBase": "Ochiq rezyumelar · Xodim tanlash · OneBase",
  "Открытые резюме": "Ochiq rezyumelar",
  "поиск по резюме": "rezyume bo'yicha qidiruv",
  "Поиск по резюме: опыт, должность, город и район, навыки — в нашей базе и на HeadHunter":
    "Rezyume bo'yicha qidiruv: tajriba, lavozim, shahar va tuman, ko'nikmalar — bizning bazada va HeadHunter'da",
  "Наша база": "Bizning baza",

  // Фильтры
  "Ключевые слова": "Kalit so'zlar",
  "Слова из резюме: склад, 1С, водитель категории C": "Rezyumedagi so'zlar: ombor, 1C, C toifali haydovchi",
  "Слова, которые должны быть в резюме": "Rezyumeda bo'lishi kerak bo'lgan so'zlar",
  "Город или регион": "Shahar yoki viloyat",
  "Район": "Tuman",
  "Город и район": "Shahar va tuman",
  "Ташкент, Самарканд…": "Toshkent, Samarqand…",
  "Чиланзар, Юнусабад…": "Chilonzor, Yunusobod…",
  "Навык и Enter: 1С, Excel, продажи": "Ko'nikma va Enter: 1C, Excel, savdo",
  "Убрать навык {s}": "{s} ko'nikmasini olib tashlash",
  "нужны все навыки": "barcha ko'nikmalar kerak",
  "Любой опыт": "Har qanday tajriba",
  "Без опыта": "Tajribasiz",
  "От 1 года": "1 yildan",
  "От 3 лет": "3 yildan",
  "От 6 лет": "6 yildan",
  "Только сохранённые": "Faqat saqlanganlar",
  "Сначала недавние": "Avval yangilari",
  "Больше опыта": "Tajribasi ko'proq",
  "Сначала сохранённые": "Avval saqlanganlar",
  "Сбросить ({n})": "Tozalash ({n})",
  "Искать в HH": "HH'da qidirish",
  "Те же условия — в базе резюме hh.uz": "Xuddi shu shartlar — hh.uz rezyume bazasida",

  // Результаты «Нашей базы»
  "Найдено кандидатов: {n}": "Topilgan nomzodlar: {n}",
  "Сохранённых кандидатов по этим условиям нет.": "Bu shartlar bo'yicha saqlangan nomzodlar yo'q.",
  "Кандидатов по этим условиям нет. Попробуйте убрать часть фильтров или поискать в HH.":
    "Bu shartlar bo'yicha nomzodlar yo'q. Filtrlarning bir qismini olib tashlang yoki HH'da qidirib ko'ring.",
  "последняя: {job}": "oxirgisi: {job}",
  "опыт: {exp}": "tajriba: {exp}",
  "{y} г. {m} мес.": "{y} y. {m} oy",
  "{y} г.": "{y} y.",
  "{m} мес.": "{m} oy",
  "не писать": "yozmaslik",
  "Навыки в резюме не выделены": "Rezyumeda ko'nikmalar ajratilmagan",
  "Резюме нет": "Rezyume yo'q",
  "активность {date}": "faollik {date}",
  "Сохранить кандидата": "Nomzodni saqlash",
  "Убрать из сохранённых": "Saqlanganlardan olib tashlash",
  "сохранён": "saqlangan",
  "{who}, {date}": "{who}, {date}",

  // «Комментарий»
  "Комментария нет": "Izoh yo'q",
  "Изменить комментарий": "Izohni o'zgartirish",
  "Показать полностью": "To'liq ko'rsatish",
  "Что важно знать о кандидате другим рекрутерам": "Boshqa rekruterlar nomzod haqida nimani bilishi muhim",
  "Видят все рекрутеры в карточке кандидата": "Nomzod kartochkasida barcha rekruterlar ko'radi",
  "изменил {who}, {date}": "{who} o'zgartirdi, {date}",
  "изменён {date}": "o'zgartirilgan {date}",

  // «HeadHunter»
  "Ищется в названии резюме": "Rezyume nomidan qidiriladi",
  "Оценить для вакансии": "Vakansiya uchun baholash",
  "Необязательно: найденные сразу получат оценку соответствия по правилам, без AI":
    "Majburiy emas: topilganlar darhol qoidalar bo'yicha moslik bahosini oladi, AI'siz",
  "Поисков HH сегодня осталось: {n}": "Bugun HH qidiruvlari qoldi: {n}",
  "Найти в HH": "HH'dan topish",
  "Поиск бесплатный: тратит только запрос поиска из лимита HH AI Search. Полное резюме и контакты открываются в карточке HH отдельно.":
    "Qidiruv bepul: faqat HH AI Search limitidan bitta qidiruv so'rovi sarflanadi. To'liq rezyume va kontaktlar HH kartochkasida alohida ochiladi.",
  "Настройки → Интеграции → HR → HH.uz": "Sozlamalar → Integratsiyalar → HR → HH.uz",
  "HH.uz не подключён. Подключите его в «Настройки → Интеграции → HR → HH.uz».":
    "HH.uz ulanmagan. Uni «Sozlamalar → Integratsiyalar → HR → HH.uz» bo'limida ulang.",
  "У аккаунта работодателя на HH нет доступа к поиску по базе резюме.": "HH'dagi ish beruvchi akkauntida rezyume bazasidan qidirish huquqi yo'q.",
  "Лимит поисков в HH на сегодня исчерпан.": "Bugungi HH qidiruvlari limiti tugadi.",
  "HH не ответил. Повторите позже.": "HH javob bermadi. Keyinroq qayta urinib ko'ring.",
  "Найдено в HH: {n}": "HH'da topildi: {n}",
  "скрыто устаревших и не ищущих работу: {n}": "eskirgan va ish qidirmayotganlar yashirildi: {n}",
  "На этой странице подходящих резюме нет.": "Bu sahifada mos rezyumelar yo'q.",
  "Каждая страница — ещё один запрос поиска HH.": "Har bir sahifa — yana bitta HH qidiruv so'rovi.",
  "Необязательно: с вакансией кандидат сразу попадёт в подбор (этап «Новые»)":
    "Majburiy emas: vakansiya bilan nomzod darhol tanlovga tushadi («Yangilar» bosqichi)",
  "Только в базу, без вакансии": "Faqat bazaga, vakansiyasiz",

  // «Первичный звонок пройден» (карточка кандидата из HH)
  "Первичный звонок пройден": "Birlamchi qo'ng'iroqdan o'tdi",
  "первичный звонок пройден": "birlamchi qo'ng'iroqdan o'tdi",
  "Первичный звонок пройден?": "Birlamchi qo'ng'iroqdan o'tdimi?",
  "Отметить звонок": "Qo'ng'iroqni belgilash",
  "Вакансия, по которой был звонок": "Qo'ng'iroq qilingan vakansiya",
  "Выберите вакансию": "Vakansiyani tanlang",
  "Выберите вакансию, на которую кандидат прошёл первичный звонок.": "Nomzod birlamchi qo'ng'iroqdan o'tgan vakansiyani tanlang.",
  "Кандидат попадёт в подбор: если его нет в базе OneBase — добавим; появится отклик на вакансию с источником HeadHunter на этапе «Новые» (Kanban «Кандидаты → HeadHunter»). Открытый отклик не дублируется — звонок запишется в историю.":
    "Nomzod tanlovga tushadi: OneBase bazasida bo'lmasa — qo'shamiz; vakansiyaga HeadHunter manbali ariza «Yangilar» bosqichida paydo bo'ladi (Kanban «Nomzodlar → HeadHunter»). Ochiq ariza takrorlanmaydi — qo'ng'iroq tarixga yoziladi.",
  "Кандидат добавлен в базу OneBase.": "Nomzod OneBase bazasiga qo'shildi.",
  "Создан отклик на «{vacancy}»: источник HeadHunter, этап «Новые» — кандидат в Kanban «Кандидаты → HeadHunter».":
    "«{vacancy}» vakansiyasiga ariza yaratildi: manba HeadHunter, «Yangilar» bosqichi — nomzod Kanban «Nomzodlar → HeadHunter» bo'limida.",
  "Отклик на «{vacancy}» возвращён в работу на этап «Новые».": "«{vacancy}» vakansiyasiga ariza «Yangilar» bosqichiga qaytarildi.",
  "Отклик на «{vacancy}» уже в работе (этап «{stage}») — звонок записан в историю.":
    "«{vacancy}» vakansiyasiga ariza allaqachon ishda («{stage}» bosqichi) — qo'ng'iroq tarixga yozildi.",
  "Первичный звонок по «{vacancy}» уже отмечен — кандидат в подборе, этап «{stage}».":
    "«{vacancy}» bo'yicha birlamchi qo'ng'iroq allaqachon belgilangan — nomzod tanlovda, «{stage}» bosqichi.",

  // Тексты сервера
  "HH.uz не подключён — подключите его в «Настройки → Интеграции → HR → HH.uz».":
    "HH.uz ulanmagan — uni «Sozlamalar → Integratsiyalar → HR → HH.uz» bo'limida ulang.",
  "HH.uz выключен — включите его в «Настройки → Интеграции → HR → HH.uz».":
    "HH.uz o'chirilgan — uni «Sozlamalar → Integratsiyalar → HR → HH.uz» bo'limida yoqing.",
  "Нет доступа к поиску по базе резюме HH: услуга «Доступ к базе резюме» не куплена или закончилась. Проверьте в «Настройки → Интеграции → HR → HH.uz» кнопкой «Проверить доступ HH».":
    "HH rezyume bazasidan qidirish huquqi yo'q: «Rezyume bazasiga kirish» xizmati sotib olinmagan yoki tugagan. «Sozlamalar → Integratsiyalar → HR → HH.uz» bo'limida «HH kirishini tekshirish» tugmasi bilan tekshiring.",
  "Суточное число запросов поиска HH по настройкам OneBase исчерпано — продолжить можно завтра или увеличить число в настройках поиска HH.":
    "OneBase sozlamalari bo'yicha HH qidiruv so'rovlarining kunlik soni tugadi — ertaga davom ettirish yoki HH qidiruv sozlamalarida sonni oshirish mumkin.",
  "Искать в HH может HR (право «Подбор персонала: управление»).": "HH'da HR qidira oladi («Xodim tanlash: boshqaruv» huquqi).",
  "Сохранять кандидатов может HR (право «Подбор персонала: управление»).": "Nomzodlarni HR saqlay oladi («Xodim tanlash: boshqaruv» huquqi).",
  "Отмечать первичный звонок может HR (право «Подбор персонала: управление»).":
    "Birlamchi qo'ng'iroqni HR belgilay oladi («Xodim tanlash: boshqaruv» huquqi).",
  "Комментарий к кандидату пишет HR (право «Подбор персонала: управление»).": "Nomzodga izohni HR yozadi («Xodim tanlash: boshqaruv» huquqi).",
  "Комментарий — не длиннее {max} символов.": "Izoh — {max} belgidan oshmasin.",
  "Нет доступа к подбору: нужно право «Подбор персонала: просмотр».": "Xodim tanlashga kirish yo'q: «Xodim tanlash: ko'rish» huquqi kerak.",
  "Стаж: «от» не больше «до», без отрицательных значений.": "Staj: «dan» «gacha»dan katta bo'lmasin, manfiy qiymatlarsiz.",
  "Опыт: без опыта, от 1, 3 или 6 лет.": "Tajriba: tajribasiz, 1, 3 yoki 6 yildan.",
  "Оценивать найденных можно только для открытой вакансии.": "Topilganlarni faqat ochiq vakansiya uchun baholash mumkin.",
  "Страница выдачи HH — от 1 до 100.": "HH natijalar sahifasi — 1 dan 100 gacha.",
  "Города «{area}» нет в справочнике регионов HH — поиск по всему Узбекистану.":
    "«{area}» shahri HH hududlar ma'lumotnomasida yo'q — butun O'zbekiston bo'yicha qidiruv.",
  "HH не ответил (сеть) — попробуйте ещё раз через минуту.": "HH javob bermadi (tarmoq) — bir daqiqadan so'ng qayta urinib ko'ring.",
  "Пропущено резюме: {n} — устарели или человек не ищет работу (настройки свежести поиска HH).":
    "O'tkazib yuborilgan rezyumelar: {n} — eskirgan yoki odam ish qidirmayapti (HH qidiruvi yangiligi sozlamalari).",
  "Найденный кандидат не найден (возможно, удалён по сроку хранения).": "Topilgan nomzod topilmadi (saqlash muddati bo'yicha o'chirilgan bo'lishi mumkin).",
  "Вакансия не найдена.": "Vakansiya topilmadi.",
  "Вакансия «{vacancy}» не открыта — выберите открытую вакансию.": "«{vacancy}» vakansiyasi ochiq emas — ochiq vakansiyani tanlang.",
  "Кандидат не найден (возможно, его данные уже удалены).": "Nomzod topilmadi (ma'lumotlari allaqachon o'chirilgan bo'lishi mumkin).",
  "Кандидат уже принят на вакансию «{vacancy}».": "Nomzod allaqachon «{vacancy}» vakansiyasiga qabul qilingan.",
  "Укажите ключевые слова, должность или навыки — HH ищет по тексту резюме.":
    "Kalit so'zlar, lavozim yoki ko'nikmalarni kiriting — HH rezyume matni bo'yicha qidiradi.",
  "Найден поиском HR в «Открытых резюме».": "HR tomonidan «Ochiq rezyumelar»da qidiruv orqali topildi.",
  "Первичный звонок пройден — кандидат передан в подбор (Kanban «Кандидаты → HeadHunter»).":
    "Birlamchi qo'ng'iroqdan o'tdi — nomzod tanlovga topshirildi (Kanban «Nomzodlar → HeadHunter»).",
  "Первичный звонок пройден — кандидат передан в подбор (Kanban «Кандидаты → HeadHunter»). Закрытая заявка возвращена в «Новый».":
    "Birlamchi qo'ng'iroqdan o'tdi — nomzod tanlovga topshirildi (Kanban «Nomzodlar → HeadHunter»). Yopilgan ariza «Yangi»ga qaytarildi.",
  "Кому открыли контакты в HeadHunter AI Search — они здесь, а не в списках найденных HH": "HeadHunter AI Search'da kontakti ochilganlar — ular shu yerda, HH topilganlar ro'yxatida emas",
  "Контакты открыты": "Kontaktlar ochilgan",
  "Кандидатов с открытыми контактами по этим условиям нет.": "Bu shartlar bo'yicha kontakti ochilgan nomzodlar yo'q.",
  "контакты открыты {date}": "kontaktlar ochilgan {date}",
  // Лента комментариев сотрудников и «Заметка о кандидате» (28.12.2026).
  "Все комментарии ({n})": "Barcha izohlar ({n})",
  "по вакансии «{vacancy}»": "«{vacancy}» vakansiyasi bo'yicha",
  "Новый комментарий": "Yangi izoh",
  "Что важно знать о кандидате другим сотрудникам": "Nomzod haqida boshqa xodimlar nimani bilishi muhim",
  "Комментарии видят только сотрудники — кандидату и AI они не уходят.": "Izohlarni faqat xodimlar ko'radi — ular nomzodga ham, AI'ga ham yuborilmaydi.",
  "Заметка о кандидате": "Nomzod haqida eslatma",
  "Заметку учитывает AI при оценке; сюда же AI-рекрутер дописывает, что выяснил.":
    "Eslatmani AI baholashda hisobga oladi; AI-rekruter aniqlaganlarini ham shu yerga yozib qo'yadi.",
  "Главное о кандидате: опыт, ожидания, ограничения": "Nomzod haqida asosiysi: tajriba, kutilmalar, cheklovlar",
  "Заметки нет": "Eslatma yo'q",
  "Изменить заметку": "Eslatmani o'zgartirish",
  "Добавить заметку": "Eslatma qo'shish",
};

export default dict;
