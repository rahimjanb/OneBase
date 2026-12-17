import type { Dict } from "../core";

/**
 * Качество (этап 6 модуля производства): проверка готовой продукции в задании на выпуск и очередь «Готовая продукция» в «Качестве»; статусы
 * проверки сырья словами ТЗ; тексты сервера — история задания, уведомления, ошибки. Шаблоны уведомлений — раньше шаблонов истории.
 */
const dict: Dict = {
  // ---------- Статусы ----------
  "Ожидает проверки": "Tekshiruvni kutmoqda",
  "Проверяется": "Tekshirilmoqda",
  "Одобрено": "Ma'qullandi",
  "На доработку": "Qayta ishlashga",
  "Отклонено": "Rad etildi",
  "Карантин": "Karantin",

  // ---------- Блок задания «Проверка готовой продукции» ----------
  "Проверка готовой продукции": "Tayyor mahsulot tekshiruvi",
  "круг {n}": "{n}-bosqich",
  "Продукция одобрена — выход можно оприходовать на склад как готовую продукцию.":
    "Mahsulot ma'qullandi — chiqishni omborga tayyor mahsulot sifatida kirim qilish mumkin.",
  "Продукция отклонена — как готовая на склад не приходуется.": "Mahsulot rad etildi — omborga tayyor mahsulot sifatida kirim qilinmaydi.",
  "Продукция на доработке — после доработки отправьте её на повторную проверку.":
    "Mahsulot qayta ishlanmoqda — qayta ishlangach, uni qayta tekshiruvga yuboring.",
  "Выход {q} приходуется на склад только после одобрения контролёром качества.": "{q} chiqish omborga faqat sifat nazoratchisi ma'qullaganidan keyin kirim qilinadi.",
  "Доработано: {text}": "Qayta ishlandi: {text}",
  "Внешний вид": "Tashqi ko'rinish",
  "Вес": "Vazn",
  "Качество": "Sifat",
  "Соответствие технологической карте": "Texnologik kartaga muvofiqlik",
  "Объём": "Hajm",
  "Соответствует": "Mos keladi",
  "Не соответствует": "Mos kelmaydi",
  "соответствует": "mos keladi",
  "не соответствует": "mos kelmaydi",
  "не проверено": "tekshirilmagan",
  "г": "g",
  "Вес образца, г": "Namuna vazni, g",
  "Проверено, {unit}": "Tekshirildi, {unit}",
  "Пояснение": "Izoh",
  "Замечания": "Izohlar",
  "Замечания: {text}": "Izohlar: {text}",
  "Фото и протоколы": "Fotosuratlar va bayonnomalar",
  "Фото": "Foto",
  "Комментарий": "Izoh",
  "Что доработать": "Nimani qayta ishlash kerak",
  "Почему отклонено": "Nega rad etildi",
  "Подтвердить: {what}": "Tasdiqlash: {what}",
  "Одобрить": "Ma'qullash",
  "Отклонить": "Rad etish",
  "Сохранить результаты": "Natijalarni saqlash",
  "Отмечено «соответствует»: {n} из {total}": "«Mos keladi» deb belgilangan: {total} tadan {n} ta",
  "Проверил: {name}": "Tekshirdi: {name}",
  "Решение: {name}": "Qaror: {name}",
  "Контролёр качества ещё не проверял продукцию.": "Sifat nazoratchisi mahsulotni hali tekshirmagan.",
  "На повторную проверку": "Qayta tekshiruvga",
  "Что доработали": "Nima qayta ishlandi",
  "Отправить на проверку": "Tekshiruvga yuborish",
  "Прежние круги проверки": "Oldingi tekshiruv bosqichlari",
  "Вес образца — больше нуля, не больше трёх знаков после запятой.": "Namuna vazni — noldan katta, verguldan keyin uch xonadan oshmasin.",
  "Проверенный объём — не меньше нуля, не больше трёх знаков после запятой.": "Tekshirilgan hajm — noldan kichik emas, verguldan keyin uch xonadan oshmasin.",
  "Одобрить можно, когда все пункты отмечены «соответствует».": "Barcha bandlar «mos keladi» deb belgilanganda ma'qullash mumkin.",
  "Напишите комментарий: что доработать или почему продукция отклонена.": "Izoh yozing: nimani qayta ishlash kerak yoki mahsulot nega rad etildi.",
  "Напишите, что доработали.": "Nima qayta ishlanganini yozing.",
  "Выход {q} приходуется на склад как «{item}» после одобрения проверки готовой продукции.":
    "{q} chiqish omborga «{item}» sifatida tayyor mahsulot tekshiruvi ma'qullanganidan keyin kirim qilinadi.",

  // ---------- «Качество»: готовая продукция ----------
  "Готовая продукция": "Tayyor mahsulot",
  "Ждут проверки": "Tekshiruvni kutmoqda",
  "На доработке": "Qayta ishlanmoqda",
  "Решения": "Qarorlar",
  "Выход задания приходуется на склад как готовая продукция только после одобрения: внешний вид, вес, качество, соответствие карте, объём, фото.":
    "Topshiriq chiqishi omborga tayyor mahsulot sifatida faqat ma'qullangandan keyin kirim qilinadi: tashqi ko'rinish, vazn, sifat, kartaga muvofiqlik, hajm, foto.",
  "Готовой продукции на проверке нет.": "Tekshiruvdagi tayyor mahsulot yo'q.",
  "Ничего не найдено.": "Hech narsa topilmadi.",
  "решение: {name}": "qaror: {name}",
  "Показаны первые {n} из {total}": "{total} tadan birinchi {n} tasi ko'rsatilgan",
  "Готовая продукция после производства и партии сырья на контроле: до одобрения продукция не приходуется, а партия не выдаётся":
    "Ishlab chiqarilgan tayyor mahsulot va nazoratdagi xomashyo partiyalari: ma'qullanmaguncha mahsulot kirim qilinmaydi, partiya berilmaydi",

  // ---------- Уведомления (раньше истории) ----------
  "Готовая продукция ждёт проверки: задание {number}": "Tayyor mahsulot tekshiruvni kutmoqda: {number} topshiriq",
  "Продукция после доработки ждёт проверки: задание {number}": "Qayta ishlangan mahsulot tekshiruvni kutmoqda: {number} topshiriq",
  "Продукция одобрена: задание {number}": "Mahsulot ma'qullandi: {number} topshiriq",
  "Продукция на доработку: задание {number}": "Mahsulot qayta ishlashga: {number} topshiriq",
  "Продукция отклонена: задание {number}": "Mahsulot rad etildi: {number} topshiriq",
  "Выход {q} {unit} можно оприходовать на склад.": "{q} {unit} chiqishni omborga kirim qilish mumkin.",

  // ---------- История задания ----------
  "Продукция ждёт проверки качества ({number}): {q} {unit}": "Mahsulot sifat tekshiruvini kutmoqda ({number}): {q} {unit}",
  "Результаты проверки записаны ({number}): соответствует {done} из {total}": "Tekshiruv natijalari yozildi ({number}): {total} tadan {done} tasi mos keladi",
  "Готовая продукция одобрена ({number})": "Tayyor mahsulot ma'qullandi ({number})",
  "Готовая продукция отправлена на доработку ({number})": "Tayyor mahsulot qayta ishlashga yuborildi ({number})",
  "Готовая продукция отклонена ({number})": "Tayyor mahsulot rad etildi ({number})",
  "Продукция после доработки отправлена на повторную проверку ({number}, круг {n})": "Qayta ishlangan mahsulot qayta tekshiruvga yuborildi ({number}, {n}-bosqich)",

  // ---------- Ошибки сервера ----------
  "Готовую продукцию проверяет контролёр качества или назначенный решать по качеству.":
    "Tayyor mahsulotni sifat nazoratchisi yoki sifat bo'yicha qaror qabul qilishga tayinlangan xodim tekshiradi.",
  "Проверка готовой продукции не найдена.": "Tayyor mahsulot tekshiruvi topilmadi.",
  "Решение — одобрить, на доработку или отклонить.": "Qaror — ma'qullash, qayta ishlashga yoki rad etish.",
  "Напишите, что доработать.": "Nimani qayta ishlash kerakligini yozing.",
  "Напишите, почему продукция отклонена.": "Mahsulot nega rad etilganini yozing.",
  "По проверке уже решено: {label}.": "Tekshiruv bo'yicha qaror allaqachon qabul qilingan: {label}.",
  "Проверку уже изменили в другом окне — обновите страницу.": "Tekshiruv boshqa oynada allaqachon o'zgartirilgan — sahifani yangilang.",
  "Одобрить можно, когда внешний вид, вес, качество, соответствие карте и объём отмечены «соответствует».":
    "Tashqi ko'rinish, vazn, sifat, kartaga muvofiqlik va hajm «mos keladi» deb belgilanganda ma'qullash mumkin.",
  "На повторную проверку отправляет мастер цеха задания, ответственный за задание или производство.":
    "Qayta tekshiruvga topshiriq sexi ustasi, topshiriq uchun mas'ul yoki ishlab chiqarish yuboradi.",
  "На повторную проверку отправляют продукцию, которую последней проверкой вернули на доработку.":
    "Qayta tekshiruvga oxirgi tekshiruvda qayta ishlashga qaytarilgan mahsulot yuboriladi.",
  "Повторная проверка уже заведена — обновите страницу.": "Qayta tekshiruv allaqachon ochilgan — sahifani yangilang.",
  "Проверки готовой продукции видят контроль качества, производство, кладовщик, снабжение и директор.":
    "Tayyor mahsulot tekshiruvlarini sifat nazorati, ishlab chiqarish, omborchi, ta'minot va direktor ko'radi.",
  "Продукция на доработке — после доработки её отправляют на повторную проверку, приходуют после одобрения.":
    "Mahsulot qayta ishlanmoqda — qayta ishlangach u qayta tekshiruvga yuboriladi, ma'qullangandan keyin kirim qilinadi.",
  "Продукция отклонена контролем качества — как готовая на склад не приходуется.":
    "Mahsulot sifat nazorati tomonidan rad etildi — omborga tayyor mahsulot sifatida kirim qilinmaydi.",
  "Выход ждёт проверки готовой продукции — приходуется после одобрения контролёром качества.":
    "Chiqish tayyor mahsulot tekshiruvini kutmoqda — sifat nazoratchisi ma'qullaganidan keyin kirim qilinadi.",
};

export default dict;
