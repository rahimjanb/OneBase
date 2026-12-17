import type { Dict } from "../core";

/**
 * Отходы по цехам (этап 8 модуля производства): страница «Отходы», блок смены, тексты сервера — история нормативов (части «изменения»
 * через «; » переводятся по отдельности), история смены, уведомления, проверки закрытия, ошибки, права. Длинные шаблоны — раньше коротких.
 */
const dict: Dict = {
  // ---------- Страница и вкладка ----------
  "Отходы · OneBase": "Chiqindilar · OneBase",
  "нормативы отходов цехов и факт смен": "sexlar chiqindi me'yorlari va smenalar fakti",
  "Нормативы отходов цехов и факт смен: у каждого цеха свои категории, единицы и нормы":
    "Sexlar chiqindi me'yorlari va smenalar fakti: har bir sexning o'z toifalari, birliklari va me'yorlari bor",
  "Цехов пока нет — начальник производства заводит их в «Настройки → Отделы → Производство → Цехи».":
    "Sexlar hali yo'q — ishlab chiqarish boshlig'i ularni «Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar»da qo'shadi.",
  "Нормативы отходов: {shop}": "Chiqindi me'yorlari: {shop}",
  "Мастер вносит факт по каждой категории при закрытии смены; выше нормы — объясняет причину, начальнику производства приходит уведомление.":
    "Usta smenani yopishda har bir toifa bo'yicha faktni kiritadi; me'yordan oshsa — sababini tushuntiradi, ishlab chiqarish boshlig'iga bildirishnoma keladi.",
  "Нормативы меняет начальник производства или пользователь с правом «Производство: нормативы отходов».":
    "Me'yorlarni ishlab chiqarish boshlig'i yoki «Ishlab chiqarish: chiqindi me'yorlari» huquqi bor foydalanuvchi o'zgartiradi.",
  "Добавить категорию": "Toifa qo'shish",
  "Изменить категорию": "Toifani o'zgartirish",
  "Например: обрезь теста": "Masalan: xamir qirqindisi",
  "Почему меняется": "Nega o'zgaryapti",
  "У цеха ещё нет категорий — в сменах вносится общий вес отходов.": "Sexda hali toifalar yo'q — smenalarda chiqindilarning umumiy og'irligi kiritiladi.",
  "Укажите норматив — число не меньше нуля.": "Me'yorni kiriting — noldan kichik bo'lmagan son.",
  "Факт смен: {from} — {to}": "Smenalar fakti: {from} — {to}",
  "Только превышения": "Faqat oshib ketganlar",
  "Все записи": "Barcha yozuvlar",
  "Превышений за период нет.": "Davr uchun oshib ketishlar yo'q.",
  "За период закрытых смен с отходами нет.": "Davr uchun chiqindili yopilgan smenalar yo'q.",
  "Объяснение": "Tushuntirish",
  "л": "l",

  // ---------- Блок смены ----------
  "Нормативы — свои у цеха. Ноль — если отходов не было; выше нормы — объясните причину.":
    "Me'yorlar — sexning o'ziniki. Chiqindi bo'lmagan bo'lsa — nol; me'yordan oshsa — sababini tushuntiring.",
  "внесите годный выход": "yaroqli chiqishni kiriting",
  "Объяснение превышения": "Oshib ketish sababi",
  "Например: новая форма, перекос листа": "Masalan: yangi qolip, list qiyshayishi",

  // ---------- Уведомления (раньше истории) ----------
  "Отходы выше нормы: смена {number}": "Chiqindilar me'yordan yuqori: {number} smena",
  "«{name}»: {q} {u1} при норме {a} {u2}": "«{name}»: {q} {u1}, me'yor {a} {u2}",

  // ---------- История смены ----------
  "Отходы выше нормы: «{name}» {q} {u1} при норме {a} {u2} ({norm})": "Chiqindilar me'yordan yuqori: «{name}» {q} {u1}, me'yor {a} {u2} ({norm})",

  // ---------- История нормативов (части через «; » — отдельно) ----------
  "Категория отходов «{name}» изменена: {change}": "«{name}» chiqindi toifasi o'zgartirildi: {change}",
  "Категория отходов «{name}»: изменён комментарий": "«{name}» chiqindi toifasi: izoh o'zgartirildi",
  "Категория отходов «{name}»: норматив {norm}, ответственный {person}": "«{name}» chiqindi toifasi: me'yor {norm}, mas'ul {person}",
  "Категория отходов «{name}»: норматив {norm}": "«{name}» chiqindi toifasi: me'yor {norm}",
  "норматив {a} → {b}": "me'yor {a} → {b}",
  "название «{a}» → «{b}»": "nomi «{a}» → «{b}»",
  "ответственный {a} → {b}": "mas'ul {a} → {b}",
  "снова действует": "yana amalda",

  // ---------- Проверки закрытия ----------
  "Отходы: внесите «{name}», {unit} (0 — если не было).": "Chiqindilar: «{name}», {unit} ni kiriting (bo'lmagan bo'lsa — 0).",
  "Отходы: «{name}» выше нормы — объясните превышение.": "Chiqindilar: «{name}» me'yordan yuqori — sababini tushuntiring.",

  // ---------- Ошибки сервера ----------
  "Назовите категорию отходов.": "Chiqindi toifasini nomlang.",
  "Единица отходов — одна из: кг, г, т, л, шт, м.": "Chiqindi birligi — quyidagilardan biri: kg, g, t, l, dona, m.",
  "Единица отходов — одна из: {list}.": "Chiqindi birligi — quyidagilardan biri: {list}.",
  "Норматив в процентах — от 0 до 100, до трёх знаков после запятой.": "Foizdagi me'yor — 0 dan 100 gacha, verguldan keyin uch xonagacha.",
  "Норматив на смену — не меньше нуля, до трёх знаков после запятой.": "Smenaga me'yor — noldan kam emas, verguldan keyin uch xonagacha.",
  "Ответственный не найден или отключён.": "Mas'ul topilmadi yoki o'chirilgan.",
  "Цех не найден — сначала добавьте его в «Настройки → Отделы → Производство → Цехи».": "Sex topilmadi — avval uni «Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar»ga qo'shing.",
  "Категория отходов не найдена.": "Chiqindi toifasi topilmadi.",
  "Категорию уже изменили в другом окне — обновите страницу.": "Toifa boshqa oynada o'zgartirildi — sahifani yangilang.",
  "В цехе уже есть категория «{name}».": "Sexda «{name}» toifasi allaqachon bor.",
  "Нормативы отходов меняет начальник производства или пользователь с правом «Производство: нормативы отходов».":
    "Chiqindi me'yorlarini ishlab chiqarish boshlig'i yoki «Ishlab chiqarish: chiqindi me'yorlari» huquqi bor foydalanuvchi o'zgartiradi.",
  "Отходы цехов видят производство, начальник производства, мастера и сотрудники цехов.":
    "Sexlar chiqindilarini ishlab chiqarish, ishlab chiqarish boshlig'i, sex ustalari va xodimlari ko'radi.",
  "Период журнала — не больше года, начало не позже конца.": "Jurnal davri — bir yildan oshmasin, boshi oxiridan keyin bo'lmasin.",
  "Отходы: одна строка на категорию.": "Chiqindilar: har bir toifaga bitta qator.",
  "Отходы: такой категории нет в цехе смены — обновите страницу.": "Chiqindilar: smena sexida bunday toifa yo'q — sahifani yangilang.",
  "Отходы «{name}»: количество не меньше нуля, с точностью до трёх знаков после запятой.": "«{name}» chiqindilari: miqdor noldan kam emas, verguldan keyin uch xonagacha aniqlikda.",

  // ---------- Права ----------
  "Нормативы отходов": "Chiqindi me'yorlari",
  "Категории отходов цехов, единицы, нормативы и ответственные — менять может только уполномоченный.":
    "Sexlar chiqindi toifalari, birliklari, me'yorlari va mas'ullari — faqat vakolatli shaxs o'zgartira oladi.",
  "Производство: нормативы отходов цехов": "Ishlab chiqarish: sexlar chiqindi me'yorlari",

  // ---------- Короткие шаблоны — последними: иначе перехватят длинные строки истории ----------
  "% от годного выпуска": "% yaroqli mahsulotdan",
  "{n} % от годного выпуска": "yaroqli mahsulotning {n} %",
  "{n} кг на смену": "smenaga {n} kg",
  "{n} г на смену": "smenaga {n} g",
  "{n} т на смену": "smenaga {n} t",
  "{n} л на смену": "smenaga {n} l",
  "{n} шт на смену": "smenaga {n} dona",
  "{n} м на смену": "smenaga {n} m",
  "{n} {unit} на смену": "smenaga {n} {unit}",
  "{unit} на смену": "smenaga {unit}",
  "на смену": "smenaga",
  "норматив {norm}": "me'yor {norm}",
  "ответственный: {name}": "mas'ul: {name}",
  "допустимо {q} {unit}": "ruxsat etilgan {q} {unit}",
  "в процентах не сравнить: выпуск в {unit}": "foizda solishtirib bo'lmaydi: ishlab chiqarish {unit} da",
  "Факт, {unit}": "Fakt, {unit}",
  "Выше нормы на {q} {unit}": "Me'yordan {q} {unit} ortiq",
};

export default dict;
