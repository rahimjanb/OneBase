import type { Dict } from "../core";

/**
 * Уведомления производства (этап 10): изменился дневной план, не выполнен план дня или смены, смена открыта, закрыта, утверждена, возвращена, нехватка и брак сырья
 * под план. Тексты сервера составные — части через «; » переводятся по отдельности (tParts), в каждой части — постоянный кусок от 4 букв.
 * Стоит до «Плана»: его короткий шаблон «Смена {n}» иначе перехватил бы «Смена SHF-… открыта: …»; после «Смен»: их «{shop}, {date},
 * смена {n}: {product}» — раньше общего «{workshop}, {date}, смена {n}».
 */
const dict: Dict = {
  // Заголовки
  "Изменился дневной план: {workshop}, {dates}": "Kunlik reja o'zgardi: {workshop}, {dates}",
  "Не выполнен план: {workshop}, {date}": "Reja bajarilmadi: {workshop}, {date}",
  "Не выполнен план смены: {number} — {p} %": "Smena rejasi bajarilmadi: {number} — {p} %",
  "Смена {number} утверждена": "{number} smenasi tasdiqlandi",
  // Прежний заголовок закрытой смены (до этапа 10) — уже лежит в уведомлениях.
  "Смена {number} ждёт утверждения": "{number} smenasi tasdiqlashni kutmoqda",
  "Задание {order}, {date}": "Topshiriq {order}, {date}",
  "Смена {number} возвращена": "{number} smenasi qaytarildi",
  "Смена {number} закрыта — ждёт утверждения": "{number} smenasi yopildi — tasdiqlashni kutmoqda",
  "Смена {number} открыта: {workshop}": "{number} smenasi ochildi: {workshop}",
  "Нехватка сырья под план: неделя {week}": "Reja uchun xomashyo yetishmaydi: hafta {week}",
  "Сырьё под план отклонено: {item}": "Reja uchun xomashyo rad etildi: {item}",

  // История плана
  "Не выполнен план дня": "Kunlik reja bajarilmadi",
  "Не выполнен план дня {date} — {list}": "{date} kungi reja bajarilmadi — {list}",

  // Части текстов
  "«{product}» {date}: было {from}, стало {to} {unit}": "«{product}» {date}: {from} edi, {to} {unit} bo'ldi",
  "«{product}»: выпущено {fact} из {plan} {unit} ({p} %)": "«{product}»: {plan} {unit} dan {fact} ishlab chiqarildi ({p} %)",
  "ещё изменений: {n}": "yana o'zgarishlar: {n}",
  "ещё продуктов: {n}": "yana mahsulotlar: {n}",
  "ещё позиций: {n}": "yana pozitsiyalar: {n}",
  "{item}: не покрыто {qty} {unit}, нужно к {date}": "{item}: qoplanmagan {qty} {unit}, {date} gacha kerak",
  "{item}: не покрыто {qty} {unit}": "{item}: qoplanmagan {qty} {unit}",
  "{date}, смена {n} ({from}–{to})": "{date}, {n}-smena ({from}–{to})",
  "мастер смены: {name}": "smena ustasi: {name}",
  "состав {n}: на месте {present}, отсутствуют {absent}": "tarkib {n}: joyida {present}, yo'q {absent}",
  "{product}: годный выход {fact} из {plan} {unit}": "{product}: yaroqli chiqish {plan} {unit} dan {fact}",
  "{product}: годный выход {fact} {unit}": "{product}: yaroqli chiqish {fact} {unit}",
  "смена ждёт утверждения": "smena tasdiqlashni kutmoqda",
  "поставка {number}": "yetkazib berish {number}",
  "осталось обеспечить под план: {qty} {unit}": "reja uchun ta'minlash qoldi: {qty} {unit}",
  "цеха: {list}": "sexlar: {list}",
  // Короткий общий шаблон — последним: «Цех кексов, 16.12.2026, смена 1».
  "{workshop}, {date}, смена {n}": "{workshop}, {date}, {n}-smena",
};

export default dict;
