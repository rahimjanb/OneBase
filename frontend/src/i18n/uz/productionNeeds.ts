import type { Dict } from "../core";

/**
 * «Снабжение → Потребности» (этап 4 модуля производства): реестр сырья под утверждённые планы, статусы покрытия, заявка на закупку из реестра,
 * отметка «поставщик отгрузил»; статус снабжения в карточке плана; тексты сервера (журнал строки, ошибки, уведомления).
 */
const dict: Dict = {
  // ---------- Экран ----------
  "Потребности в сырье · OneBase": "Xomashyo ehtiyojlari · OneBase",
  "Потребности в сырье": "Xomashyo ehtiyojlari",
  "Потребности": "Ehtiyojlar",
  "сырьё под план производства": "ishlab chiqarish rejasi uchun xomashyo",
  "Сырьё под утверждённые планы производства: сколько нужно, к какому дню, чем покрыто и что закупить":
    "Tasdiqlangan ishlab chiqarish rejalari uchun xomashyo: qancha kerak, qaysi kunga, nima bilan qoplangan va nimani xarid qilish kerak",
  "Требуется закупка": "Xarid qilish kerak",
  "Заказано": "Buyurtma qilingan",
  "Готово к производству": "Ishlab chiqarishga tayyor",
  "Срочные": "Shoshilinch",
  "обычный": "oddiy",
  "высокий": "yuqori",
  "Пересчитано: {at}": "Qayta hisoblandi: {at}",
  "Заявка на закупку: {n} поз.": "Xarid arizasi: {n} ta pozitsiya",
  "Заявка на закупку: всё непокрытое ({n})": "Xarid arizasi: barcha qoplanmagan ({n})",
  "На эту неделю нет утверждённых планов производства — потребности нет.": "Bu haftaga tasdiqlangan ishlab chiqarish rejalari yo'q — ehtiyoj yo'q.",
  "По утверждённым планам: {plans}": "Tasdiqlangan rejalar bo'yicha: {plans}",
  "Сырьё, артикул, цех": "Xomashyo, artikul, sex",
  "Потребности в сырье на эту неделю нет.": "Bu haftaga xomashyo ehtiyoji yo'q.",
  "По плану": "Reja bo'yicha",
  "Осталось обеспечить": "Ta'minlash qoldi",
  "На складе": "Omborda",
  "Поступает": "Kelmoqda",
  "В заявках": "Arizalarda",
  "Не покрыто": "Qoplanmagan",
  "Нужно к": "Kerak bo'ladigan kun",
  "Выбрать для заявки": "Arizaga tanlash",
  "резерв {q}": "zaxira {q}",
  "к {date}": "{date} gacha",
  "не нужна": "kerak emas",
  "поставка не успевает": "yetkazib berish ulgurmaydi",
  "прошло {n} дн.": "{n} kun o'tdi",
  "через {n} дн.": "{n} kundan keyin",
  "Осталось по дням": "Kunlar bo'yicha qoldi",
  "Всё уже выдано или дни прошли.": "Hammasi berilgan yoki kunlar o'tib ketgan.",
  "Выдано по заданиям: {q}": "Topshiriqlar bo'yicha berildi: {q}",
  "на приёмке: {q}": "qabulda: {q}",
  "Поставки": "Yetkazib berishlar",
  "Ожидаемых поставок нет.": "Kutilayotgan yetkazib berishlar yo'q.",
  "срок {date}": "muddat {date}",
  "осталось привезти {q}": "olib kelish qoldi {q}",
  "на приёмке {q}": "qabulda {q}",
  "Ещё не отгружено": "Hali jo'natilmagan",
  "Снять «в пути»": "«Yo'lda» belgisini olib tashlash",
  "Поставщик отгрузил": "Yetkazib beruvchi jo'natdi",
  "Заявки на закупку": "Xarid arizalari",
  "Открытых заявок с этим сырьём нет.": "Bu xomashyo bilan ochiq arizalar yo'q.",
  "Покрытие по порядку: годный остаток на действующих складах (партии — одобренные и в сроке, за вычетом резерва) → привезено и ждёт проверки или приёмки → в пути (поставщик отгрузил) → заказано (договор тендера или «Куплено»). Не покрыто — нужна закупка; заявка создаётся только на непокрытое сверх уже заявленного.":
    "Qoplash tartibi: amaldagi omborlardagi yaroqli qoldiq (partiyalar — ma'qullangan va muddatida, zaxiradan tashqari) → olib kelingan va tekshiruv yoki qabulni kutmoqda → yo'lda (yetkazib beruvchi jo'natgan) → buyurtma qilingan (tender shartnomasi yoki «Sotib olindi»). Qoplanmagani — xarid kerak; ariza faqat allaqachon so'ralgandan ortiq qoplanmagan miqdorga tuziladi.",
  "Статус снабжения — из реестра «Снабжение → Потребности» по всем цехам недели.": "Ta'minot holati — haftaning barcha sexlari bo'yicha «Ta'minot → Ehtiyojlar» reyestridan.",
  "нужно к {date}": "{date} gacha kerak",

  // ---------- Тексты сервера: журнал строки ----------
  "Потребность по плану: {qty} {unit}, осталось обеспечить {left} — {label}": "Reja bo'yicha ehtiyoj: {qty} {unit}, ta'minlash qoldi {left} — {label}",
  "Статус сырья: {from} → {to}": "Xomashyo holati: {from} → {to}",
  "Потребность снята: сырьё больше не нужно по утверждённым планам недели": "Ehtiyoj olib tashlandi: haftaning tasdiqlangan rejalari bo'yicha xomashyo endi kerak emas",
  "Создана заявка на закупку {number}: {qty} {unit}": "Xarid arizasi yaratildi {number}: {qty} {unit}",
  "Поставщик отгрузил: {number} в пути": "Yetkazib beruvchi jo'natdi: {number} yo'lda",
  "Снята отметка «в пути»: {number}": "«Yo'lda» belgisi olib tashlandi: {number}",

  // ---------- Тексты сервера: ошибки ----------
  "Потребность в сырье видят снабжение, кладовщик, директор и начальник производства.": "Xomashyo ehtiyojini ta'minot, omborchi, direktor va ishlab chiqarish boshlig'i ko'radi.",
  "Строка потребности не найдена.": "Ehtiyoj qatori topilmadi.",
  "Заявку на закупку сырья создаёт снабжение (право «Снабжение: обработка заявок»), финансист или аналитик.":
    "Xomashyo xarid arizasini ta'minot («Ta'minot: arizalarni qayta ishlash» huquqi), moliyachi yoki tahlilchi tuzadi.",
  "Новая заявка не нужна: всё недостающее уже заказано, в пути или есть в заявках на закупку.":
    "Yangi ariza kerak emas: yetishmayotgan hamma narsa allaqachon buyurtma qilingan, yo'lda yoki xarid arizalarida bor.",
  "Потребность уже пересчитали — обновите страницу.": "Ehtiyoj allaqachon qayta hisoblangan — sahifani yangilang.",
  "Отметить поставку «в пути» может снабжение.": "Yetkazib berishni «yo'lda» deb ta'minot belgilaydi.",
  "Тендер не найден.": "Tender topilmadi.",
  "Тендер уже поставлен или отменён.": "Tender allaqachon yetkazilgan yoki bekor qilingan.",
  "Покупка не найдена.": "Xarid topilmadi.",
  "Покупка уже поставлена или отменена.": "Xarid allaqachon yetkazilgan yoki bekor qilingan.",
  "Неизвестный тип поставки.": "Noma'lum yetkazib berish turi.",

  // ---------- Тексты сервера: уведомления и заявка ----------
  "Нужна закупка сырья под план: неделя {week}": "Reja uchun xomashyo xaridi kerak: hafta {week}",
  "Сырьё поступило и готово к производству: неделя {week}": "Xomashyo keldi va ishlab chiqarishga tayyor: hafta {week}",
  "Сырьё под план производства {week}": "Ishlab chiqarish rejasi uchun xomashyo {week}",
  "Не хватает сырья под утверждённые планы производства: не покрыто остатком, поставками и другими заявками.":
    "Tasdiqlangan ishlab chiqarish rejalari uchun xomashyo yetishmaydi: qoldiq, yetkazib berishlar va boshqa arizalar bilan qoplanmagan.",
};

export default dict;
