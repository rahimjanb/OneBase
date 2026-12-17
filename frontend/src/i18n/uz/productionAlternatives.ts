import type { Dict } from "../core";

/**
 * Альтернативное сырьё (этап 5 модуля производства): блок технологической карты, замена сырья в задании на выпуск с подтверждением
 * технолога; тексты сервера — история альтернатив (заголовок и части через «; »), история задания, ошибки, уведомления.
 * Шаблоны уведомлений — раньше шаблонов истории с тем же началом: первый подходящий шаблон побеждает.
 */
const dict: Dict = {
  // ---------- Техкарта: блок «Альтернативное сырьё» ----------
  "Альтернативное сырьё": "Muqobil xomashyo",
  "Добавить альтернативу": "Muqobil qo'shish",
  "Чем можно заменить основное сырьё при нехватке — для всех версий карты. В задании замена делается только после подтверждения технолога или начальника производства.":
    "Asosiy xomashyo yetishmaganda uni nima bilan almashtirish mumkin — kartaning barcha versiyalari uchun. Topshiriqda almashtirish faqat texnolog yoki ishlab chiqarish boshlig'i tasdiqlaganidan keyin amalga oshiriladi.",
  "Основное сырьё": "Asosiy xomashyo",
  "Коэффициент замены": "Almashtirish koeffitsienti",
  "Допустимо, % потребности": "Ruxsat etilgan, ehtiyojning %",
  "Не больше на задание": "Bir topshiriqqa ko'pi bilan",
  "1 {mainUnit} основного = {q} {unit} альтернативы": "Asosiyning 1 {mainUnit} = muqobilning {q} {unit}",
  "1 {mainUnit} = {q} {unit}": "1 {mainUnit} = {q} {unit}",
  "Условия применения": "Qo'llash shartlari",
  "Альтернатив пока нет — добавьте, чем можно заменить сырьё при нехватке.":
    "Hozircha muqobillar yo'q — yetishmaganda xomashyoni nima bilan almashtirish mumkinligini qo'shing.",
  "Альтернатив пока нет.": "Hozircha muqobillar yo'q.",
  "→ {name}": "→ {name}",
  "до {p} % потребности": "ehtiyojning {p} % gacha",
  "не больше {q} на задание": "bir topshiriqqa {q} dan ko'p emas",
  "Ограничения: {text}": "Cheklovlar: {text}",
  "Условия: {text}": "Shartlar: {text}",
  "Отключена": "O'chirilgan",
  "нет в этой версии": "bu versiyada yo'q",
  "на складах {q}": "omborlarda {q}",
  "замен: {count}": "almashtirishlar: {count}",
  "Изменить альтернативу {name}": "{name} muqobilini o'zgartirish",
  "Выберите основное сырьё из состава карты.": "Karta tarkibidan asosiy xomashyoni tanlang.",
  "Выберите альтернативное сырьё из каталога склада.": "Ombor katalogidan muqobil xomashyoni tanlang.",
  "Альтернатива должна отличаться от основного сырья.": "Muqobil asosiy xomashyodan farq qilishi kerak.",
  "Коэффициент замены — больше нуля, не больше шести знаков после запятой.":
    "Almashtirish koeffitsienti — noldan katta, verguldan keyin oltitadan ko'p bo'lmagan raqam.",
  "Допустимая доля замены — больше нуля и не больше 100 %.": "Ruxsat etilgan almashtirish ulushi — noldan katta va 100 % dan oshmasin.",
  "Лимит на задание — больше нуля или пусто (без лимита).": "Topshiriq limiti — noldan katta yoki bo'sh (limitsiz).",
  "Отозвана": "Qaytarib olingan",
  "Импортирована из Excel: состав без этапов. Распределите компоненты по этапам (замес, выпечка, начинка, глазурь, упаковка…) — в черновике или новой версии.":
    "Excel'dan import qilingan: tarkib bosqichlarsiz. Komponentlarni bosqichlar bo'yicha taqsimlang (qorish, pishirish, ichi, glazur, qadoqlash…) — qoralamada yoki yangi versiyada.",

  // ---------- Задание: блок «Замена сырья» ----------
  "Замена сырья": "Xomashyoni almashtirish",
  "ждут подтверждения: {count}": "tasdiq kutmoqda: {count}",
  "Альтернативы из технологической карты. Замена меняет задание только после подтверждения технолога или начальника производства — тогда кладовщик выдаёт альтернативу.":
    "Muqobillar texnologik kartadan olinadi. Almashtirish topshiriqni faqat texnolog yoki ishlab chiqarish boshlig'i tasdiqlaganidan keyin o'zgartiradi — shundan so'ng omborchi muqobilni beradi.",
  "Подтверждают: {names}": "Tasdiqlaydi: {names}",
  "осталось выдать {left} · годного на складе {available}": "berish qoldi {left} · omborda yaroqlisi {available}",
  "на подтверждении {q}": "tasdiqlanishda {q}",
  "свободно {q}": "bo'sh {q}",
  "можно заменить до {q}": "{q} gacha almashtirish mumkin",
  "Предложение: {main} → {alt}": "Taklif: {main} → {alt}",
  "Предложить замену": "Almashtirishni taklif qilish",
  "Заменить, {unit}": "Almashtirish, {unit}",
  "выдать {q}": "berish {q}",
  "Отправить на подтверждение": "Tasdiqlashga yuborish",
  "предложил {name}": "taklif qildi: {name}",
  "на складе тогда: {main}, {alt}": "o'shanda omborda: {main}, {alt}",
  "После подтверждения потребность «{main}» уменьшится на {q}, а «{alt}» — добавится {a}. Кладовщик выдаст альтернативу по заданию.":
    "Tasdiqlangandan keyin «{main}» ehtiyoji {q} ga kamayadi, «{alt}» esa {a} ga qo'shiladi. Omborchi muqobilni topshiriq bo'yicha beradi.",
  "Задание не изменится; автору придёт уведомление с причиной.": "Topshiriq o'zgarmaydi; muallifga sababi bilan bildirishnoma keladi.",
  "Предложение будет отозвано; задание не изменится.": "Taklif qaytarib olinadi; topshiriq o'zgarmaydi.",
  "Напишите, почему замена не подходит.": "Almashtirish nima uchun mos emasligini yozing.",
  "Отклонить замену": "Almashtirishni rad etish",
  "Отозвать замену": "Almashtirishni qaytarib olish",
  "замена: вместо «{name}»": "almashtirish: «{name}» o'rniga",
  "Укажите, сколько основного сырья заменить.": "Qancha asosiy xomashyoni almashtirishni ko'rsating.",
  "Количество — больше нуля.": "Miqdor — noldan katta.",
  "Количество — не больше трёх знаков после запятой.": "Miqdor — verguldan keyin uchtadan ko'p bo'lmagan raqam.",
  "Больше допустимого по этой альтернативе.": "Bu muqobil bo'yicha ruxsat etilganidan ko'p.",
  "Альтернативы на складе задания не хватает.": "Topshiriq omborida muqobil yetarli emas.",
  "Основного сырья на складе хватает — напишите, почему нужна замена.": "Omborda asosiy xomashyo yetarli — nima uchun almashtirish kerakligini yozing.",

  // ---------- Сервер: уведомления (раньше шаблонов истории с тем же началом) ----------
  "Нужно подтвердить замену сырья: задание {number}": "Xomashyoni almashtirishni tasdiqlash kerak: topshiriq {number}",
  "Замена сырья подтверждена: задание {number}": "Xomashyoni almashtirish tasdiqlandi: topshiriq {number}",
  "Замена сырья отклонена: задание {number}": "Xomashyoni almashtirish rad etildi: topshiriq {number}",
  "Есть альтернативы по карте: не хватает сырья под задание {number}": "Karta bo'yicha muqobillar bor: {number} topshirig'i uchun xomashyo yetishmaydi",

  // ---------- Сервер: история альтернатив карты (заголовок и части комментария) ----------
  "Добавлена альтернатива: {main} → {alt}": "Muqobil qo'shildi: {main} → {alt}",
  "Альтернатива изменена: {main} → {alt}": "Muqobil o'zgartirildi: {main} → {alt}",
  "Альтернатива отключена: {main} → {alt}": "Muqobil o'chirildi: {main} → {alt}",
  "Альтернатива снова действует: {main} → {alt}": "Muqobil yana amalda: {main} → {alt}",
  "коэффициент 1 {unit} = {q}": "koeffitsient 1 {unit} = {q}",
  "не действует": "amalda emas",
  "коэффициент: {from} → {to}": "koeffitsient: {from} → {to}",
  "доля: {from} → {to}": "ulush: {from} → {to}",
  "лимит на задание: {from} → {to}": "topshiriq limiti: {from} → {to}",
  "ограничения: {from} → {to}": "cheklovlar: {from} → {to}",
  "условия: {from} → {to}": "shartlar: {from} → {to}",

  // ---------- Сервер: история задания ----------
  "Предложена замена сырья: {what}": "Xomashyoni almashtirish taklif qilindi: {what}",
  "Замена сырья подтверждена: {what}; потребность «{name}» — {q}": "Xomashyoni almashtirish tasdiqlandi: {what}; «{name}» ehtiyoji — {q}",
  "Замена сырья отклонена: {what}": "Xomashyoni almashtirish rad etildi: {what}",
  "Замена сырья отозвана: {what}": "Xomashyoni almashtirish qaytarib olindi: {what}",
  // Выдача альтернативы: в списке выданного — «вместо …» (без партий — в скобках, с партией — после номера партии).
  "{text} (вместо «{name}»)": "{text} («{name}» o'rniga)",
  "{text}, вместо «{name}»)": "{text}, «{name}» o'rniga)",
  "Есть альтернативное сырьё по карте — замену можно предложить в задании.": "Karta bo'yicha muqobil xomashyo bor — almashtirishni topshiriqda taklif qilish mumkin.",
  "Задание закрыто до решения по замене": "Topshiriq almashtirish bo'yicha qaror qabul qilinmasdan yopildi",
  "Задание отменено до решения по замене": "Topshiriq almashtirish bo'yicha qaror qabul qilinmasdan bekor qilindi",

  // ---------- Сервер: ошибки ----------
  "Альтернативное сырьё видят производство, технолог, кладовщик, снабжение и директор.":
    "Muqobil xomashyoni ishlab chiqarish, texnolog, omborchi, ta'minot va direktor ko'radi.",
  "Альтернативное сырьё ведёт технолог — нужно право «Производство: рецептуры».":
    "Muqobil xomashyoni texnolog yuritadi — «Ishlab chiqarish: retsepturalar» huquqi kerak.",
  "Допустимая доля замены — больше нуля и не больше 100 %, до двух знаков после запятой.":
    "Ruxsat etilgan almashtirish ulushi — noldan katta va 100 % dan oshmasin, verguldan keyin ikkitagacha raqam.",
  "Лимит на задание — больше нуля, не больше трёх знаков после запятой (или пусто — без лимита).":
    "Topshiriq limiti — noldan katta, verguldan keyin uchtadan ko'p bo'lmagan raqam (yoki bo'sh — limitsiz).",
  "Альтернатива не найдена в этой карте.": "Bu kartada muqobil topilmadi.",
  "Основное и альтернативное сырьё у записи не меняются — отключите её и добавьте новую.":
    "Yozuvda asosiy va muqobil xomashyo o'zgarmaydi — uni o'chirib, yangisini qo'shing.",
  "Альтернативу уже изменили в другом окне — обновите страницу.": "Muqobil boshqa oynada allaqachon o'zgartirilgan — sahifani yangilang.",
  "Основное сырьё — позиция из состава этой версии карты.": "Asosiy xomashyo — karta shu versiyasi tarkibidagi pozitsiya.",
  "Альтернативное сырьё не найдено в каталоге склада.": "Muqobil xomashyo ombor katalogida topilmadi.",
  "«{name}» отключена в каталоге — выберите действующую позицию.": "«{name}» katalogda o'chirilgan — amaldagi pozitsiyani tanlang.",
  "Замена «{main}» на «{alt}» уже есть в карте — измените её.": "«{main}» ni «{alt}» ga almashtirish kartada allaqachon bor — uni o'zgartiring.",
  "Замена «{main}» на «{alt}» уже есть в карте, отключена — включите её.":
    "«{main}» ni «{alt}» ga almashtirish kartada allaqachon bor, o'chirilgan — uni yoqing.",
  "Альтернатив в карте — до {n}.": "Kartada muqobillar — {n} tagacha.",
  "Такая замена уже есть в карте — обновите страницу.": "Bunday almashtirish kartada allaqachon bor — sahifani yangilang.",
  "Единица «{unit}» не подходит для «{name}» — выберите из: {list}.": "«{unit}» birligi «{name}» uchun mos emas — quyidagilardan tanlang: {list}.",
  "Коэффициент в единице склада «{unit}» — {q}: должен быть больше нуля и не больше {limit} на единицу основного сырья.":
    "Ombor birligi «{unit}» dagi koeffitsient — {q}: noldan katta va asosiy xomashyo birligiga {limit} dan oshmasligi kerak.",
  "Замену предлагает мастер цеха задания, ответственный за задание или производство.":
    "Almashtirishni topshiriq sexi ustasi, topshiriq uchun mas'ul yoki ishlab chiqarish taklif qiladi.",
  "Выберите альтернативу из технологической карты задания.": "Topshiriq texnologik kartasidan muqobilni tanlang.",
  "«{name}» нет в задании — заменять нечего.": "Topshiriqda «{name}» yo'q — almashtiradigan narsa yo'q.",
  "Сколько заменить — больше нуля, не больше трёх знаков после запятой.": "Qancha almashtirish — noldan katta, verguldan keyin uchtadan ko'p bo'lmagan raqam.",
  "«{name}» на складе хватает — напишите, почему нужна замена.": "Omborda «{name}» yetarli — nima uchun almashtirish kerakligini yozing.",
  "Свою замену не подтверждают — её подтверждает другой технолог или начальник производства.":
    "O'z almashtirishingizni tasdiqlamaysiz — uni boshqa texnolog yoki ishlab chiqarish boshlig'i tasdiqlaydi.",
  "Основного сырья замены уже нет в задании.": "Almashtirishning asosiy xomashyosi topshiriqda endi yo'q.",
  "Свою замену не отклоняют — её можно отозвать.": "O'z almashtirishingizni rad etmaysiz — uni qaytarib olish mumkin.",
  "Отозвать замену может тот, кто её предложил, или производство.": "Almashtirishni uni taklif qilgan kishi yoki ishlab chiqarish qaytarib olishi mumkin.",
  "Замена не найдена в этом задании.": "Bu topshiriqda almashtirish topilmadi.",
  "По замене уже решено: {state}.": "Almashtirish bo'yicha qaror qabul qilingan: {state}.",
  "Замену уже изменили в другом окне — обновите страницу.": "Almashtirish boshqa oynada allaqachon o'zgartirilgan — sahifani yangilang.",
  "Замену сырья подтверждает технолог или начальник производства.": "Xomashyoni almashtirishni texnolog yoki ishlab chiqarish boshlig'i tasdiqlaydi.",
  "Задание ещё не выпущено — замену предлагают по выпущенному заданию.":
    "Topshiriq hali chiqarilmagan — almashtirish chiqarilgan topshiriq bo'yicha taklif qilinadi.",
  "Задание закрыто или отменено — замены по нему не проводятся.": "Topshiriq yopilgan yoki bekor qilingan — u bo'yicha almashtirishlar o'tkazilmaydi.",
  "Альтернатива «{name}» отключена технологом — замену можно только отклонить.":
    "«{name}» muqobili texnolog tomonidan o'chirilgan — almashtirishni faqat rad etish mumkin.",
  "«{name}» отключена в каталоге склада.": "«{name}» ombor katalogida o'chirilgan.",
  "«{name}» сейчас заменить нельзя: допустимое количество по этой альтернативе исчерпано или всё основное уже выдано. Отклоните замену и предложите заново.":
    "«{name}» ni hozir almashtirib bo'lmaydi: bu muqobil bo'yicha ruxsat etilgan miqdor tugagan yoki barcha asosiy xomashyo berilgan. Almashtirishni rad eting va qaytadan taklif qiling.",
  "«{name}» сейчас заменить нельзя: допустимое количество по этой альтернативе исчерпано или всё основное уже выдано.":
    "«{name}» ni hozir almashtirib bo'lmaydi: bu muqobil bo'yicha ruxsat etilgan miqdor tugagan yoki barcha asosiy xomashyo berilgan.",
  "«{name}» можно заменить не больше {q} — с учётом допустимой доли, лимита на задание, уже выданного и других предложенных замен. Отклоните замену и предложите заново.":
    "«{name}» ni {q} dan ko'p bo'lmagan miqdorda almashtirish mumkin — ruxsat etilgan ulush, topshiriq limiti, berilgan va boshqa taklif qilingan almashtirishlarni hisobga olib. Almashtirishni rad eting va qaytadan taklif qiling.",
  "«{name}» можно заменить не больше {q} — с учётом допустимой доли, лимита на задание, уже выданного и других предложенных замен.":
    "«{name}» ni {q} dan ko'p bo'lmagan miqdorda almashtirish mumkin — ruxsat etilgan ulush, topshiriq limiti, berilgan va boshqa taklif qilingan almashtirishlarni hisobga olib.",
  "«{alt}» на складе задания свободно {free}, а нужно {need}. Подтвердить замену сейчас нельзя.":
    "Topshiriq omborida «{alt}» dan {free} bo'sh, kerak esa {need}. Almashtirishni hozir tasdiqlab bo'lmaydi.",
  "«{alt}» на складе задания свободно {free}, а нужно {need}.": "Topshiriq omborida «{alt}» dan {free} bo'sh, kerak esa {need}.",
  "Задание или замену уже изменили в другом окне — обновите страницу.": "Topshiriq yoki almashtirish boshqa oynada allaqachon o'zgartirilgan — sahifani yangilang.",
  "Выход задания {number}": "{number} topshirig'i chiqishi",
  "Задание на выпуск видят производство, технолог, кладовщик, снабжение и директор, а мастер цеха и ответственный — своё задание.":
    "Ishlab chiqarish topshirig'ini ishlab chiqarish, texnolog, omborchi, ta'minot va direktor ko'radi, sex ustasi va mas'ul esa — o'z topshirig'ini.",
};

export default dict;
