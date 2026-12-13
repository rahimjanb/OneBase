import type { Dict } from "../core";

/**
 * «Продажи → ТП → Маршрут и GPS»: карта дня, хронология, точные отметки Linko, неделя/месяц —
 * app/(app)/sales/agents/[id]/route, components/sales/AgentRouteMap.tsx, AgentTabs.tsx, lib/sales/agent-route.ts;
 * «Интеграции → Linko → Сопоставление» — components/integrations/LinkoMappingCheck.tsx, lib/integrations.ts.
 */
const dict: Dict = {
  // Вкладки и шапка
  "Разделы ТП": "TP bo'limlari",
  "Маршрут и GPS": "Marshrut va GPS",
  "Начало работы:": "Ish boshlanishi:",
  "Окончание:": "Tugashi:",
  "День идёт": "Kun davom etmoqda",
  "День завершён": "Kun yakunlangan",
  "Нет отметок в Linko": "Linkoda belgilar yo'q",
  "Сравнить с днём": "Kun bilan solishtirish",
  "Данные Linko загружены: {date}": "Linko ma'lumotlari yuklangan: {date}",

  // Показатели дня
  "Время начала работы": "Ish boshlanish vaqti",
  "Время окончания работы": "Ish tugash vaqti",
  "Общее рабочее время": "Umumiy ish vaqti",
  "Общее время в точках": "Nuqtalardagi umumiy vaqt",
  "Среднее время в точке": "Nuqtadagi o'rtacha vaqt",
  "Время в движении": "Harakatdagi vaqt",
  "Пройденное расстояние": "Bosib o'tilgan masofa",
  "Всего визитов": "Jami tashriflar",
  "Посещено точек": "Borilgan nuqtalar",
  "Пропущено точек": "O'tkazib yuborilgan nuqtalar",
  "Точек маршрута": "Marshrut nuqtalari",
  "Посещено / пропущено": "Borildi / o'tkazib yuborildi",
  "Первая отметка": "Birinchi belgi",
  "Первая – последняя отметка": "Birinchi – oxirgi belgi",
  "От первой до последней отметки": "Birinchi belgidan oxirgisigacha",
  "Между ними": "Ular orasida",
  "Заказы с GPS": "GPS li buyurtmalar",
  "Заказы далеко от точки": "Nuqtadan uzoqdagi buyurtmalar",
  "Продал, сум": "Sotdi, so'm",
  "Визитов": "Tashriflar",
  "Дней с отметками": "Belgili kunlar",
  "Медиана по дням с отметками": "Belgili kunlar bo'yicha mediana",
  "Linko не передаёт начало рабочего дня": "Linko ish kuni boshlanishini bermaydi",
  "Linko не передаёт конец рабочего дня": "Linko ish kuni tugashini bermaydi",
  "приход и уход Linko не передаёт": "kelish va ketishni Linko bermaydi",
  "Приход, уход и время в точке Linko не передаёт": "Kelish, ketish va nuqtadagi vaqtni Linko bermaydi",
  "нужен GPS-трек": "GPS-trek kerak",
  "GPS-трека в Linko нет": "Linkoda GPS-trek yo'q",
  "первая отметка дня": "kunning birinchi belgisi",
  "последняя отметка дня": "kunning oxirgi belgisi",
  "Первая отметка дня": "Kunning birinchi belgisi",
  "Последняя отметка дня": "Kunning oxirgi belgisi",
  "первая отметка {time}": "birinchi belgi {time}",
  "последняя отметка {time}": "oxirgi belgi {time}",
  "от первой до последней отметки — {span}": "birinchi belgidan oxirgisigacha — {span}",
  "между отметками — {n}, с дорогой": "belgilar orasida — {n}, yo'l bilan",
  "отметка одна": "belgi bitta",
  "отметок нет": "belgilar yo'q",
  "Отметок ещё нет": "Hali belgilar yo'q",
  "отметок в Linko": "Linkodagi belgilar",
  "точек маршрута {n} · отметок {m}": "marshrut nuqtalari {n} · belgilar {m}",
  "впереди {n}": "oldinda {n}",
  "без визита {n}": "tashrifsiz {n}",
  "без визита {n} · с GPS {g}": "tashrifsiz {n} · GPS bilan {g}",
  "заказов {n} · без визита {w}": "buyurtmalar {n} · tashrifsiz {w}",
  "дальше {m} м от точки: {n}": "nuqtadan {m} m dan uzoq: {n}",
  "медиана; начало дня Linko не передаёт": "mediana; kun boshlanishini Linko bermaydi",
  "медиана; от первой до последней — {span}": "mediana; birinchisidan oxirgisigacha — {span}",
  "«Посещено / из» — точки с визитом и точки маршрута дня; первая и последняя отметка — визиты в Linko (начало и конец рабочего дня Linko не передаёт).":
    "«Borildi / dan» — tashrif bo'lgan nuqtalar va kun marshruti nuqtalari; birinchi va oxirgi belgi — Linkodagi tashriflar (ish kuni boshlanishi va tugashini Linko bermaydi).",

  // Карта
  "Карта дня": "Kun xaritasi",
  "Карта маршрута дня": "Kun marshruti xaritasi",
  "Показать весь маршрут": "Butun marshrutni ko'rsatish",
  "Время у меток": "Belgilar yonida vaqt",
  "Приблизьте карту, чтобы увидеть время у всех меток · скрыто подписей: {n}":
    "Barcha belgilar vaqtini ko'rish uchun xaritani yaqinlashtiring · yashirilgan yozuvlar: {n}",
  "заказ {time}": "buyurtma {time}",
  "Сегодня ({today}) отметок и заказов в Linko ещё нет — показан последний день с отметками: {day}":
    "Bugun ({today}) Linko'da belgilar va buyurtmalar hali yo'q — belgilar bo'lgan oxirgi kun ko'rsatilgan: {day}",
  "Открыть сегодня": "Bugunni ochish",
  "Нажмите на метку — точка, время отметки Linko, заказы и расстояние до точки":
    "Belgini bosing — nuqta, Linko belgisi vaqti, buyurtmalar va nuqtagacha masofa",
  "Нет точек с координатами: в этот день у ТП нет визитов и заказов в Linko":
    "Koordinatali nuqtalar yo'q: bu kuni TPda Linkoda tashrif va buyurtmalar yo'q",
  "Линия маршрута не строится: Linko не передаёт GPS-трек. На карте — отметки визитов (координаты точки) и места оформления заказов (GPS телефона ТП).":
    "Marshrut chizig'i chizilmaydi: Linko GPS-trekni bermaydi. Xaritada — tashrif belgilari (nuqta koordinatalari) va buyurtma rasmiylashtirilgan joylar (TP telefoni GPS).",
  "без координат (нет на карте): {n}": "koordinatasiz (xaritada yo'q): {n}",
  "Координаты": "Koordinatalar",
  "Координаты точки: {coords}": "Nuqta koordinatalari: {coords}",
  "Где был телефон: {coords}": "Telefon qayerda edi: {coords}",
  "До точки: {d}": "Nuqtagacha: {d}",
  "{d} от точки": "nuqtadan {d}",
  "GPS заказа: {d} от точки": "Buyurtma GPS: nuqtadan {d}",
  "без GPS": "GPS siz",
  "нет координат точки": "nuqta koordinatalari yo'q",
  "{n} км": "{n} km",
  "Визит отмечен в Linko": "Tashrif Linkoda belgilangan",
  "Визит отмечен в Linko: {times}": "Tashrif Linkoda belgilangan: {times}",
  "Повторный визит отмечен в Linko": "Takroriy tashrif Linkoda belgilangan",
  "Заказ оформлен": "Buyurtma rasmiylashtirildi",
  "Заказ оформлен в {time} · {sum} сум": "Buyurtma {time} da rasmiylashtirildi · {sum} so'm",
  "Заказ {time} · {sum} сум": "Buyurtma {time} · {sum} so'm",
  "заказ {time} · {sum} сум": "buyurtma {time} · {sum} so'm",
  "Заказ без визита": "Tashrifsiz buyurtma",
  "Точка маршрута — визита не было": "Marshrut nuqtasi — tashrif bo'lmagan",
  "Точка маршрута — визит ещё впереди": "Marshrut nuqtasi — tashrif hali oldinda",
  "требует проверки": "tekshirish kerak",
  "требует проверки: заказ без визита или далеко от точки": "tekshirish kerak: tashrifsiz buyurtma yoki nuqtadan uzoqda",
  "требует проверки: заказ без визита или дальше {m} м от точки": "tekshirish kerak: tashrifsiz buyurtma yoki nuqtadan {m} m dan uzoqda",
  "дальше {m} м — требует проверки": "{m} m dan uzoq — tekshirish kerak",
  "Время визита — отметка Linko; приход, уход и время в точке Linko не передаёт":
    "Tashrif vaqti — Linko belgisi; kelish, ketish va nuqtadagi vaqtni Linko bermaydi",

  // Легенда
  "первая отметка": "birinchi belgi",
  "последняя отметка": "oxirgi belgi",
  "посещённая точка": "borilgan nuqta",
  "точка маршрута без визита": "tashrifsiz marshrut nuqtasi",
  "точки маршрута без визита": "tashrifsiz marshrut nuqtalari",
  "где оформлен заказ (GPS телефона)": "buyurtma rasmiylashtirilgan joy (telefon GPS)",
  "Впереди": "Oldinda",

  // Хронология и таблица точек
  "Хронология дня": "Kun xronologiyasi",
  "По времени Linko (Ташкент), до секунды": "Linko vaqti bo'yicha (Toshkent), soniyagacha",
  "Начало рабочего дня": "Ish kuni boshlanishi",
  "Завершение рабочего дня": "Ish kuni yakuni",
  "с прошлой отметки {n}": "oldingi belgidan {n}",
  "Без визита (время по плану Linko не передаёт):": "Tashrifsiz (rejadagi vaqtni Linko bermaydi):",
  "без визита": "tashrifsiz",
  "Точки дня": "Kun nuqtalari",
  "Время прибытия": "Kelish vaqti",
  "Время визита (Linko)": "Tashrif vaqti (Linko)",
  "Время ухода": "Ketish vaqti",
  "Продолжительность": "Davomiyligi",
  "Посещён": "Borilgan",
  "Не посещён": "Borilmagan",
  "Точка без координат": "Koordinatasiz nuqta",
  "Отметки выполненных визитов в Linko, с повторными визитами в ту же точку":
    "Linkodagi bajarilgan tashriflar belgilari, o'sha nuqtaga takroriy tashriflar bilan",
  "Время зарегистрированного события в Linko — до секунды": "Linkoda qayd etilgan hodisa vaqti — soniyagacha",
  "Плановое время визита Linko не передаёт: в маршруте есть только день.":
    "Tashrifning rejadagi vaqtini Linko bermaydi: marshrutda faqat kun bor.",
  "Начало и конец рабочего дня, приход и уход, время в точке и пройденное расстояние Linko не передаёт — показано «Нет данных». У визита в Linko одна отметка — момент закрытия визита или оформления заказа.":
    "Ish kuni boshlanishi va tugashi, kelish va ketish, nuqtadagi vaqt va bosib o'tilgan masofani Linko bermaydi — «Ma'lumot yo'q» ko'rsatilgan. Linkoda tashrifning bitta belgisi bor — tashrif yopilgan yoki buyurtma rasmiylashtirilgan payt.",

  // Неделя / месяц
  "Нажмите на день — карта и хронология этого дня": "Kunni bosing — shu kunning xaritasi va xronologiyasi",

  // Сопоставление Linko ↔ OneBase
  "Сопоставление Linko ↔ OneBase": "Linko ↔ OneBase moslashtirish",
  "Сотрудники и точки визитов и заказов, которых нет в справочниках; точки без координат":
    "Ma'lumotnomalarda yo'q tashrif va buyurtmalar xodimlari va nuqtalari; koordinatasiz nuqtalar",
  "Проверить сопоставление": "Moslashtirishni tekshirish",
  "Проверено: {date}": "Tekshirildi: {date}",
  "Проверка читает только базу OneBase и в Linko не обращается.": "Tekshiruv faqat OneBase bazasini o'qiydi va Linkoga murojaat qilmaydi.",
  "Всё сопоставлено: у каждого визита и заказа есть сотрудник и точка.":
    "Hammasi moslashtirilgan: har bir tashrif va buyurtmaning xodimi va nuqtasi bor.",
  "Показаны первые {n}": "Birinchi {n} tasi ko'rsatilgan",
  "ID Linko": "Linko ID",
  "Сотрудник не найден в справочнике Linko": "Xodim Linko ma'lumotnomasida topilmadi",
  "Визиты и заказы есть, а в списке пользователей Linko его нет — обычно уволенный ТП. В отчётах он идёт под своим id.":
    "Tashrif va buyurtmalar bor, lekin Linko foydalanuvchilari ro'yxatida u yo'q — odatda ishdan bo'shagan TP. Hisobotlarda u o'z id si bilan chiqadi.",
  "Точка не найдена в справочнике Linko": "Nuqta Linko ma'lumotnomasida topilmadi",
  "Визиты или заказы ссылаются на точку, которой нет в копии: «Синхронизировать сейчас».":
    "Tashrif yoki buyurtmalar nusxada yo'q nuqtaga ishora qiladi: «Hozir sinxronlash».",
  "Визиты за 90 дней есть, а координат нет — на карте маршрута её не будет. Координаты задаются в Linko.":
    "90 kunda tashriflar bor, lekin koordinatalar yo'q — marshrut xaritasida u bo'lmaydi. Koordinatalar Linkoda kiritiladi.",
  "Пользователь OneBase привязан к несуществующему ТП": "OneBase foydalanuvchisi mavjud bo'lmagan TPga bog'langan",
  "Исправьте охват пользователя: «Настройки → Пользователи».": "Foydalanuvchi qamrovini tuzating: «Sozlamalar → Foydalanuvchilar».",
  "Визит без точки или без сотрудника": "Nuqtasiz yoki xodimsiz tashrif",
  "Такие визиты не попадают ни в день ТП, ни на карту.": "Bunday tashriflar na TP kuniga, na xaritaga tushadi.",

  // Разовые дозагрузки Linko
  "Скидки строк заказов (разовая дозагрузка)": "Buyurtma qatorlari chegirmalari (bir martalik qo'shimcha yuklash)",
  "GPS заказов (разовая дозагрузка)": "Buyurtmalar GPS (bir martalik qo'shimcha yuklash)",
};

export default dict;
