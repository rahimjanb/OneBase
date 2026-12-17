import type { Dict } from "../core";

/**
 * «Настройки → Отделы → Производство → Настройки производства → Цехи» (17.12): новый цех, отдел — цехом, название, смены, мастера, сотрудники,
 * подразделения Verifix и нормативы отходов цеха; кнопки «Цехи» в плане и «Изменить в настройках» на странице «Отходы»; ошибки сервера.
 * Подключён до словаря плана — короткие шаблоны плана и смен не перехватывают эти тексты.
 */
const dict: Dict = {
  "Настройки производства": "Ishlab chiqarish sozlamalari",
  "Руководители отдела и «Настройки производства»: цехи, смены, мастера, сотрудники цехов и нормативы отходов.":
    "Bo'lim rahbarlari va «Ishlab chiqarish sozlamalari»: sexlar, smenalar, ustalar, sex xodimlari va chiqindi me'yorlari.",
  "Цехи, смены, люди и нормативы. План, смены и отходы берут эти данные отсюда.":
    "Sexlar, smenalar, odamlar va me'yorlar. Reja, smenalar va chiqindilar bu ma'lumotlarni shu yerdan oladi.",
  "Цехи": "Sexlar",
  "Отсюда план, смены и отходы берут цехи, рабочие дни, время смен, мастеров, сотрудников и нормативы. Цех — отдел OneBase.":
    "Reja, smenalar va chiqindilar sexlar, ish kunlari, smena vaqti, ustalar, xodimlar va me'yorlarni shu yerdan oladi. Sex — OneBase bo'limi.",
  "Новый цех": "Yangi sex",
  "Назовите цех.": "Sexga nom bering.",
  "Например: Цех вафель": "Masalan: Vafli sexi",
  "Создать цех": "Sex yaratish",
  "Создаётся новый отдел OneBase и цех в нём: пн–сб, две смены с 08:00 — дальше настройте под цех.":
    "Yangi OneBase bo'limi va unda sex yaratiladi: du–sh, 08:00 dan ikki smena — keyin sexga moslab sozlang.",
  "Цехов пока нет — создайте цех или сделайте цехом отдел ниже.": "Sexlar hali yo'q — sex yarating yoki quyidagi bo'limni sex qiling.",
  "Другие отделы": "Boshqa bo'limlar",
  "Отдел, который уже есть в OneBase, можно сделать цехом — его люди и подразделения Verifix сохранятся.":
    "OneBase'da bor bo'limni sex qilish mumkin — uning odamlari va Verifix bo'linmalari saqlanadi.",
  "пользователей: {n}": "foydalanuvchilar: {n}",
  "Сделать цехом": "Sex qilish",
  "смен в день: {n}": "kuniga smenalar: {n}",
  "мастеров: {n}": "ustalar: {n}",
  "сотрудников цеха: {n}": "sex xodimlari: {n}",
  "в Verifix: {n}": "Verifix'da: {n}",
  "категорий отходов: {n}": "chiqindi toifalari: {n}",
  "Название цеха": "Sex nomi",
  "Основные отделы компании здесь не переименовываются.": "Kompaniyaning asosiy bo'limlari bu yerda qayta nomlanmaydi.",
  "Цех действует — планируется и открывает смены": "Sex ishlaydi — rejalashtiriladi va smenalar ochadi",
  "Время смен": "Smenalar vaqti",
  "{n}-я": "{n}-smena",
  "Открывают и закрывают смены цеха, делят день по сменам, предлагают изменения плана.":
    "Sex smenalarini ochadi va yopadi, kunni smenalarga bo'ladi, rejaga o'zgartirish taklif qiladi.",
  "Руководитель отдела цеха — мастер без назначения: {names}": "Sex bo'limi rahbari — tayinlanmasdan usta: {names}",
  "В списках — сотрудники отдела цеха и все, у кого есть доступ к «Производству». Нет нужного человека — администратор выдаёт ему роль «Мастер смены» или «Работник производства» в «Настройки → Пользователи».":
    "Ro'yxatlarda — sex bo'limi xodimlari va «Ishlab chiqarish»ga kirish huquqi borlar. Kerakli odam yo'q bo'lsa — administrator unga «Sozlamalar → Foydalanuvchilar»da «Smena ustasi» yoki «Ishlab chiqarish ishchisi» rolini beradi.",
  "Сохранить цех": "Sexni saqlash",
  "Нормативы отходов загружаются…": "Chiqindi me'yorlari yuklanmoqda…",
  "Нормативы отходов — у действующего цеха.": "Chiqindi me'yorlari — ishlayotgan sexda.",
  "Подразделения Verifix": "Verifix bo'linmalari",
  "работают: {n}": "ishlaydi: {n}",
  "По ним смены показывают явку по табелю и первыми предлагают работников цеха — в смену ставят сотрудников Verifix; дочерние подразделения входят сами.":
    "Ular bo'yicha smenalar tabel bo'yicha kelishni ko'rsatadi va birinchi navbatda sex ishchilarini taklif qiladi — smenaga Verifix xodimlari qo'yiladi; quyi bo'linmalar o'zi kiradi.",
  "Справочники Verifix ещё не загружены — подразделения появятся после синхронизации Verifix.":
    "Verifix ma'lumotnomalari hali yuklanmagan — bo'linmalar Verifix sinxronlashidan keyin paydo bo'ladi.",
  "не привязаны": "bog'lanmagan",
  "Привязать подразделение Verifix": "Verifix bo'linmasini bog'lash",
  "+ подразделение": "+ bo'linma",
  "{name} — сейчас у «{shop}»": "{name} — hozir «{shop}»da",
  "Нормативы меняют в «Настройки → Отделы → Производство → Цехи».": "Me'yorlar «Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar»da o'zgartiriladi.",
  "Изменить в настройках": "Sozlamalarda o'zgartirish",
  "Создайте цехи в «Настройки → Отделы → Производство → Цехи»: рабочие дни, смены, мастера и сотрудники.":
    "Sexlarni «Sozlamalar → Bo'limlar → Ishlab chiqarish → Sexlar»da yarating: ish kunlari, smenalar, ustalar va xodimlar.",
  "Цехи настраивает начальник производства; мастер видит план своего цеха.": "Sexlarni ishlab chiqarish boshlig'i sozlaydi; usta o'z sexi rejasini ko'radi.",
  "Настроить цехи": "Sexlarni sozlash",

  // ---------- Ошибки сервера ----------
  "Новый цех создаёт": "Yangi sexni yaratadi",
  "Название цеха — от 2 до 100 знаков.": "Sex nomi — 2 dan 100 belgigacha.",
  "Отдел «{name}» уже есть — отметьте его цехом в списке «Другие отделы».":
    "«{name}» bo'limi allaqachon bor — uni «Boshqa bo'limlar» ro'yxatida sex deb belgilang.",
  "Отдел с таким кодом уже добавили в другом окне — обновите страницу.": "Bunday kodli bo'lim boshqa oynada qo'shildi — sahifani yangilang.",
  "Отдел «{name}» уже есть.": "«{name}» bo'limi allaqachon bor.",
  "У цеха — до 100 подразделений Verifix.": "Sexda — 100 tagacha Verifix bo'linmasi.",
  "Подразделение Verifix не найдено — синхронизируйте справочники Verifix.": "Verifix bo'linmasi topilmadi — Verifix ma'lumotnomalarini sinxronlang.",
  // ---------- Работники производства в Verifix ----------
  "Работники производства в Verifix": "Verifix'dagi ishlab chiqarish xodimlari",
  "В смену мастер ставит только работающих сотрудников Verifix из этих подразделений и из подразделений цехов — с дочерними. Пользователи OneBase без Verifix в смену не попадают.":
    "Usta smenaga faqat shu bo'linmalar va sexlar bo'linmalaridan (quyi bo'linmalari bilan) ishlayotgan Verifix xodimlarini qo'yadi. Verifix'da bo'lmagan OneBase foydalanuvchilari smenaga tushmaydi.",
  "Подразделения отдела «Производство»": "«Ishlab chiqarish» bo'limi bo'linmalari",
  "Привязать подразделение Verifix к производству": "Verifix bo'linmasini ishlab chiqarishga biriktirish",
  "Привязать «{name}» · {n}": "«{name}»ni biriktirish · {n}",
  "Дочерние подразделения входят сами. Число — работающих вместе с дочерними.": "Quyi bo'linmalar o'zi kiradi. Son — quyi bo'linmalar bilan birga ishlayotganlar.",
  "Через цехи": "Sexlar orqali",
  "У цехов подразделения не привязаны — это делается в карточке цеха ниже.": "Sexlarga bo'linmalar biriktirilmagan — bu quyidagi sex kartasida qilinadi.",
  "В производстве пока никого — мастерам некого ставить в смену. Привяжите подразделения.":
    "Ishlab chiqarishda hozircha hech kim yo'q — ustalar smenaga hech kimni qo'ya olmaydi. Bo'linmalarni biriktiring.",
  "Подразделения Verifix производства привязывает": "Ishlab chiqarishning Verifix bo'linmalarini biriktiradi",
  "У производства — до 100 подразделений Verifix.": "Ishlab chiqarishda — 100 tagacha Verifix bo'linmasi.",
  "Подразделения уже изменили в другом окне — обновите страницу.": "Bo'linmalar boshqa oynada o'zgartirilgan — sahifani yangilang.",
  "Подразделение «{name}» привязано к цеху «{owner}» — оно и так в производстве.": "«{name}» bo'linmasi «{owner}» sexiga bog'langan — u baribir ishlab chiqarishda.",
  "Подразделение «{name}» привязано ко всему отделу «Производство» — снимите его в блоке «Работники производства в Verifix».":
    "«{name}» bo'linmasi butun «Ishlab chiqarish» bo'limiga bog'langan — uni «Verifix'dagi ishlab chiqarish xodimlari» blokida olib tashlang.",
  "Подразделение «{name}» привязано к отделу «{owner}» — перепривязать его можно в настройках Verifix.":
    "«{name}» bo'linmasi «{owner}» bo'limiga bog'langan — uni Verifix sozlamalarida qayta bog'lash mumkin.",
};

export default dict;
