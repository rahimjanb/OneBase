import type { Dict } from "../core";

/** HR → «Подбор» → «Вакансии»: источник OneBase / HeadHunter, синхронизация статусов с HH, архив; «Интеграции → HR → HH.uz». */
const dict: Dict = {
  "ещё не сверялась с HH": "HH bilan hali solishtirilmagan",
  "ещё не сверялась": "hali solishtirilmagan",
  "Закрыть вакансию?": "Vakansiya yopilsinmi?",
  "Кандидаты в работе ({n}) получат отказ «вакансия закрыта». История вакансии и кандидатов сохранится.":
    "Ishdagi nomzodlar ({n}) «vakansiya yopildi» rad javobini oladi. Vakansiya va nomzodlar tarixi saqlanadi.",
  "Вакансия перестанет быть активной. История вакансии и кандидатов сохранится.": "Vakansiya faol bo'lmaydi. Vakansiya va nomzodlar tarixi saqlanadi.",
  "Закрыть и на HH": "HH da ham yopish",
  "Закрыть здесь и на HH": "Bu yerda va HH da yopish",
  "Вакансия уйдёт в архив hh.uz и перестанет принимать отклики. Вернуть её на HH можно только повторной публикацией на hh.ru (платно).":
    "Vakansiya hh.uz arxiviga o'tadi va javob qabul qilmaydi. Uni HH ga faqat hh.ru da qayta e'lon qilib qaytarish mumkin (pullik).",
  "Записей пока нет.": "Hozircha yozuvlar yo'q.",
  "Закрыть на HH": "HH da yopish",
  "Из архива": "Arxivdan chiqarish",
  "Импортирована из hh.uz: название, город, зарплату и описание берём из HH, когда они там меняются. Отдел, рекрутер и AI-настройки — поля OneBase.":
    "hh.uz dan import qilingan: nomi, shahar, maosh va tavsif HH da o'zgarganda HH dan olinadi. Bo'lim, rekruter va AI sozlamalari — OneBase maydonlari.",
  "Создана в OneBase. На HH сама не публикуется.": "OneBase da yaratilgan. HH ga o'zi e'lon qilinmaydi.",
  "Вакансия на HH": "HH dagi vakansiya",
  "с {when} — кандидаты, отклики и история сохранены": "{when} dan — nomzodlar, javoblar va tarix saqlangan",
  "В OneBase вакансия открыта, а на hh.uz — в архиве: отклики с HH не придут. Вернуть её на HH можно только повторной публикацией на hh.ru (платно).":
    "OneBase da vakansiya ochiq, hh.uz da esa arxivda: HH dan javoblar kelmaydi. Uni HH ga faqat hh.ru da qayta e'lon qilib qaytarish mumkin (pullik).",
  "Чтобы брать отклики с HH, свяжите вакансию с вакансией hh.uz в": "HH dan javoblarni olish uchun vakansiyani hh.uz vakansiyasi bilan bog'lang:",
  "настройках HH.uz": "HH.uz sozlamalari",
  "в работе {n}": "ishda {n}",
  "HH: сверено {when}": "HH: solishtirildi {when}",
  "На hh.uz вакансия в архиве: вернуть её туда можно только повторной публикацией на hh.ru (платно). Открыть вакансию в OneBase?":
    "hh.uz da vakansiya arxivda: uni u yerga faqat hh.ru da qayta e'lon qilib qaytarish mumkin (pullik). Vakansiya OneBase da ochilsinmi?",
  "Архивные": "Arxivdagilar",
  "Связать с hh.uz": "hh.uz bilan bog'lash",
  "Источник и HeadHunter": "Manba va HeadHunter",
  "Вакансии HH в общем списке OneBase": "HH vakansiyalari OneBase umumiy ro'yxatida",
  "Журнал синхронизации вакансий": "Vakansiyalar sinxronizatsiyasi jurnali",
  "Отдел для импортированных вакансий": "Import qilingan vakansiyalar bo'limi",
  "Потом отдел можно поменять у каждой вакансии — синхронизация его не перезапишет.":
    "Keyin har bir vakansiyada bo'limni o'zgartirish mumkin — sinxronizatsiya uni qayta yozmaydi.",
  "Вакансия закрыта.": "Vakansiya yopildi.",
  "Вакансия закрыта в OneBase.": "Vakansiya OneBase da yopildi.",
  "HH не подтвердил закрытие: {error}": "HH yopilishni tasdiqlamadi: {error}",
  "Вакансия закрыта в OneBase. На HH она остаётся опубликованной.": "Vakansiya OneBase da yopildi. HH da u e'lon qilingan holda qoladi.",
  "Вакансия в архиве: её кандидаты и история сохранены.": "Vakansiya arxivda: uning nomzodlari va tarixi saqlangan.",
  "Вакансия возвращена из архива (закрыта).": "Vakansiya arxivdan qaytarildi (yopiq).",
  "HH подтвердил: вакансия закрыта и перенесена в архив hh.uz.": "HH tasdiqladi: vakansiya yopildi va hh.uz arxiviga o'tkazildi.",
  "Импортировать вакансии из HH": "HH dan vakansiyalarni import qilish",
  "По умолчанию — HR": "Standart — HR",
  "Импортировано из HH: {n}": "HH dan import qilingan: {n}",
  "При каждой синхронизации (раз в 15 минут и кнопкой) опубликованные вакансии подключённого менеджера HH появляются в «Подбор → Вакансии» с источником HeadHunter — по одной записи на вакансию HH, без дублей. Закрыли или удалили вакансию на HH — в OneBase она закрывается и уходит в архив; кандидаты и история сохраняются.":
    "Har bir sinxronizatsiyada (15 daqiqada bir marta va tugma bilan) ulangan HH menejerining e'lon qilingan vakansiyalari «Xodim tanlash → Vakansiyalar» bo'limida HeadHunter manbasi bilan paydo bo'ladi — har bir HH vakansiyasi uchun bitta yozuv, takrorlarsiz. HH da vakansiya yopilsa yoki o'chirilsa — OneBase da u yopiladi va arxivga o'tadi; nomzodlar va tarix saqlanadi.",
  "опубликована на HH": "HH da e'lon qilingan",
  "на HH закрыта для откликов": "HH da javoblar uchun yopiq",
  "на HH в архиве": "HH da arxivda",
  "удалена на HH": "HH da o'chirilgan",
  "не найдена на HH": "HH da topilmadi",
  "Город, занятость": "Shahar, bandlik",
  "Подключено: {name}. Отклики по связанным вакансиям загружаются раз в 15 минут.":
    "Ulangan: {name}. Bog'langan vakansiyalar bo'yicha javoblar 15 daqiqada bir marta yuklanadi.",
  "Работодатель регистрирует приложение на dev.hh.ru и указывает в нём redirect_uri ниже. Список откликов на свои вакансии в API HH бесплатный; резюме через API не загружаются — просмотр расходует лимит HH.":
    "Ish beruvchi dev.hh.ru da ilovani ro'yxatdan o'tkazadi va unda quyidagi redirect_uri ni ko'rsatadi. HH API da o'z vakansiyalariga javoblar ro'yxati bepul; rezyumelar API orqali yuklanmaydi — ko'rish HH limitini sarflaydi.",
  "Последняя синхронизация {when}: {message}": "Oxirgi sinxronizatsiya {when}: {message}",
  "По умолчанию выключено: соглашение разработчика HH (п. 4.6) запрещает передавать данные, полученные через сервис, третьим сервисам. Включайте после подтверждения юриста. Резюме, загруженные файлом, — не про это.":
    "Standart bo'yicha o'chirilgan: HH dasturchi kelishuvi (4.6-band) xizmat orqali olingan ma'lumotlarni uchinchi xizmatlarga berishni taqiqlaydi. Yurist tasdiqlagandan keyin yoqing. Fayl bilan yuklangan rezyumelar bunga kirmaydi.",
  "Завершаем подключение…": "Ulanish yakunlanmoqda…",
  "HH.uz подключён: {name}.": "HH.uz ulandi: {name}.",
};

export default dict;
