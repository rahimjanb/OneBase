import type { Dict } from "../core";

/**
 * Испарение (этап 7 модуля производства): блок смены, список «ждёт подтверждения», норматив в техкарте; тексты сервера — история смены
 * (вложенные части: «{p} % ({kg} кг) при норме…» и допуск переводятся своими шаблонами — с допуском раньше, чем без него), уведомления,
 * ошибки, права.
 */
const dict: Dict = {
  // ---------- Статусы ----------
  "Возвращено на уточнение": "Aniqlashtirishga qaytarildi",

  // ---------- Блок смены ----------
  "Считается по массе до и после выпечки. При закрытии смены записывается и ждёт подтверждения начальника производства или технолога.":
    "Pishirishdan oldingi va keyingi massa bo'yicha hisoblanadi. Smena yopilganda yoziladi va ishlab chiqarish boshlig'i yoki texnolog tasdig'ini kutadi.",
  "Норматив — по техкарте: 100 % минус выход этапа выпечки. Подтверждает начальник производства или уполномоченный технолог.":
    "Me'yor — texnologik karta bo'yicha: 100 % minus pishirish bosqichi chiqishi. Ishlab chiqarish boshlig'i yoki vakolatli texnolog tasdiqlaydi.",
  "ещё не записано": "hali yozilmagan",
  "не записано": "yozilmagan",
  "До и после выпечки": "Pishirishdan oldin va keyin",
  "Фактическое испарение": "Haqiqiy bug'lanish",
  "Норматив": "Me'yor",
  "Записал: {name}": "Yozdi: {name}",
  "Подтвердил: {name}": "Tasdiqladi: {name}",
  "Вернул на уточнение: {name}": "Aniqlashtirishga qaytardi: {name}",
  "Подтвердить испарение": "Bug'lanishni tasdiqlash",
  "Вернуть на уточнение": "Aniqlashtirishga qaytarish",
  "Что уточнить": "Nimani aniqlashtirish kerak",
  "История подтверждений": "Tasdiqlashlar tarixi",
  "Комментарий к выпечке": "Pishirishga izoh",
  "Испарение ждёт подтверждения": "Bug'lanish tasdiqlashni kutmoqda",
  "норма {n} %": "me'yor {n} %",
  "Испарение по норме: {p} %": "Me'yor bo'yicha bug'lanish: {p} %",
  "считается как 100 % минус выход выпечки": "100 % minus pishirish chiqishi sifatida hisoblanadi",
  "Испарение {p} % ({kg} кг) — норма {n} %{range}, отклонение {d} п.п. · выход {y} %":
    "Bug'lanish {p} % ({kg} kg) — me'yor {n} %{range}, og'ish {d} f.p. · chiqish {y} %",

  // ---------- Допуск (и в UI, и вложенной частью текстов сервера) ----------
  "допуск {a}–{b} %": "ruxsat {a}–{b} %",
  "не меньше {a} %": "kamida {a} %",
  "не больше {a} %": "ko'pi bilan {a} %",

  // ---------- Уведомления (раньше шаблонов истории) ----------
  "Испарение вне нормы: смена {number}": "Bug'lanish me'yordan tashqarida: {number} smena",
  "Испарение ждёт подтверждения: смена {number}": "Bug'lanish tasdiqlashni kutmoqda: {number} smena",
  "Испарение возвращено на уточнение: смена {number}": "Bug'lanish aniqlashtirishga qaytarildi: {number} smena",
  "«{stage}»: {p} % при норме {n} %": "«{stage}»: {p} %, me'yor {n} %",

  // ---------- История смены ----------
  "Испарение на этапе «{stage}» изменилось после подтверждения — нужно подтвердить снова: {what}":
    "«{stage}» bosqichidagi bug'lanish tasdiqlangandan keyin o'zgardi — qayta tasdiqlash kerak: {what}",
  "Испарение на этапе «{stage}» подтверждено: {what}": "«{stage}» bosqichidagi bug'lanish tasdiqlandi: {what}",
  "Испарение на этапе «{stage}» возвращено на уточнение: {what}": "«{stage}» bosqichidagi bug'lanish aniqlashtirishga qaytarildi: {what}",
  "Испарение на этапе «{stage}»: {what}": "«{stage}» bosqichidagi bug'lanish: {what}",
  // Вложенная часть: с допуском и пометкой — раньше, без допуска — последней (иначе «норма» захватила бы допуск).
  "{p} % ({kg} кг) при норме {n} % ({range}), отклонение {d} п.п. — вне допуска": "{p} % ({kg} kg), me'yor {n} % ({range}), og'ish {d} f.p. — ruxsatdan tashqarida",
  "{p} % ({kg} кг) при норме {n} % ({range}), отклонение {d} п.п.": "{p} % ({kg} kg), me'yor {n} % ({range}), og'ish {d} f.p.",
  "{p} % ({kg} кг) при норме {n} %, отклонение {d} п.п.": "{p} % ({kg} kg), me'yor {n} %, og'ish {d} f.p.",

  // ---------- Ошибки сервера ----------
  "Массу до и после выпечки и причину отклонения испарения вносят оператор, начальник производства или мастер смены с правом «Производство: ввод испарения».":
    "Pishirishdan oldingi va keyingi massani hamda bug'lanish og'ishi sababini operator, ishlab chiqarish boshlig'i yoki «Ishlab chiqarish: bug'lanishni kiritish» huquqi bor smena ustasi kiritadi.",
  "Массу до и после выпечки вносят оператор, начальник производства или мастер смены с правом «Производство: ввод испарения».":
    "Pishirishdan oldingi va keyingi massani operator, ishlab chiqarish boshlig'i yoki «Ishlab chiqarish: bug'lanishni kiritish» huquqi bor smena ustasi kiritadi.",
  "Испарение подтверждает начальник производства или уполномоченный технолог (право «Производство: подтверждение испарения»).":
    "Bug'lanishni ishlab chiqarish boshlig'i yoki vakolatli texnolog tasdiqlaydi («Ishlab chiqarish: bug'lanishni tasdiqlash» huquqi).",
  "Испарение не найдено.": "Bug'lanish topilmadi.",
  "Испарение подтверждают у закрытой или утверждённой смены.": "Bug'lanish yopilgan yoki tasdiqlangan smenada tasdiqlanadi.",
  "Испарение уже изменили в другом окне — обновите страницу.": "Bug'lanish boshqa oynada o'zgartirildi — sahifani yangilang.",
  "Испарение уже подтверждено.": "Bug'lanish allaqachon tasdiqlangan.",
  "Испарение уже возвращено на уточнение.": "Bug'lanish allaqachon aniqlashtirishga qaytarilgan.",
  "Напишите, что уточнить по испарению.": "Bug'lanish bo'yicha nimani aniqlashtirish kerakligini yozing.",
  "Испарение смен видят производство, начальник производства и технологи.": "Smenalar bug'lanishini ishlab chiqarish, ishlab chiqarish boshlig'i va texnologlar ko'radi.",

  // ---------- Права ----------
  "Ввод испарения мастером": "Usta tomonidan bug'lanishni kiritish",
  "Мастер смены вносит массу до и после выпечки и причину отклонения испарения.":
    "Smena ustasi pishirishdan oldingi va keyingi massani hamda bug'lanish og'ishi sababini kiritadi.",
  "Подтверждение испарения": "Bug'lanishni tasdiqlash",
  "Уполномоченный технолог подтверждает фактическое испарение смен или возвращает на уточнение.":
    "Vakolatli texnolog smenalarning haqiqiy bug'lanishini tasdiqlaydi yoki aniqlashtirishga qaytaradi.",
  "Производство: ввод испарения мастером смены": "Ishlab chiqarish: smena ustasi tomonidan bug'lanishni kiritish",
  "Производство: подтверждение испарения (уполномоченный технолог)": "Ishlab chiqarish: bug'lanishni tasdiqlash (vakolatli texnolog)",
};

export default dict;
