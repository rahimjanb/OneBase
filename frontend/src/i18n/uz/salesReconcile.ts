import type { Dict } from "../core";

/** «Первичка → Республика → Сверка с Linko» и столбцы веса и артикула отгрузок ГП в «Источниках данных». Слова — из словаря «Полевого контроля». */
const salesReconcile: Dict = {
  "перемещения Завод → склад региона против таблицы ГП": "Zavod → mintaqa ombori uzatmalari TM jadvaliga qarshi",
  "перемещения Завод → склад региона против первички · совпало по весу {ok} из {n} · клик по региону — разбор по товарам":
    "Zavod → mintaqa ombori uzatmalari birlamchiga qarshi · og'irlik bo'yicha {ok} / {n} mos · mintaqani bosing — tovarlar bo'yicha",
  "Таблица отгрузок ГП не подключена. Привяжите лист «Сотув маълумотлар Базаси» к полю «Отгрузки дилерам (ГП)» в разделе":
    "TM jo'natmalar jadvali ulanmagan. «Сотув маълумотлар Базаси» varag'ini «Dilerlarga jo'natmalar (TM)» maydoniga ulang — bo'lim:",
  "В привязке «Отгрузки дилерам (ГП)» нет веса. Выберите столбцы «Вес всего» и «Артикул/Товар» и синхронизируйте в разделе":
    "«Dilerlarga jo'natmalar (TM)» ulanishida og'irlik yo'q. «Вес всего» va «Артикул/Товар» ustunlarini tanlab, sinxronlang — bo'lim:",
  "Linko, кг": "Linko, kg",
  "Первичка, кг": "Birlamchi, kg",
  "Linko, сум": "Linko, so'm",
  "Первичка, сум": "Birlamchi, so'm",
  в: "в",
  "{region}: товары с расхождением («в» — возврат)": "{region}: farqli tovarlar («в» — qaytarish)",
  "За {month} нет ни перемещений Linko, ни строк таблицы ГП.": "{month} uchun na Linko uzatmalari, na TM jadvali qatorlari bor.",
  "в таблице: {name}": "jadvalda: {name}",
  "Linko — перемещения со склада «Завод» на склад региона, статус «принят», месяц по дате доставки; возврат — перемещение склада региона на «Завод». Первичка — таблица ГП («Сотув маълумотлар Базаси»), сумма по цене дилера; дилер сводится к региону по «Дилеру региона» и его другим именам в «Настройках продаж». Совпало — по весу, разница меньше 0,5 кг; суммы на «да / нет» не влияют.":
    "Linko — «Zavod» omboridan mintaqa omboriga uzatmalar, holat «qabul qilingan», oy yetkazish sanasi bo'yicha; qaytarish — mintaqa omboridan «Zavod»ga uzatma. Birlamchi — TM jadvali («Сотув маълумотлар Базаси»), diler narxida; diler mintaqaga «Savdo sozlamalari»dagi «Mintaqa dileri» va uning boshqa nomlari orqali bog'lanadi. Mos — og'irlik bo'yicha, farq 0,5 kg dan kam; summalar «ha / yo'q»ga ta'sir qilmaydi.",
  "Linko получен {linko}; таблица ГП — по {sheet}.": "Linko {linko} da olingan; TM jadvali — {sheet} gacha.",
  "строк за {month} нет": "{month} uchun qatorlar yo'q",
  "В первичке, но не регионы (в сверку не входят):": "Birlamchida bor, lekin mintaqa emas (solishtirishga kirmaydi):",
  "Если это дилер региона — добавьте имя в «Настройках продаж → Регионы».": "Agar bu mintaqa dileri bo'lsa — ismini «Savdo sozlamalari → Mintaqalar»ga qo'shing.",
  "«В пути» — перемещения с завода, ещё не принятые в Linko (статус «отдан» или «подтверждён»), всего {kg} кг: в первичке они уже есть, поэтому регион расходится до приёмки.":
    "«Yo'lda» — zavoddan Linko'da hali qabul qilinmagan uzatmalar (holat «berilgan» yoki «tasdiqlangan»), jami {kg} kg: birlamchida ular allaqachon bor, shuning uchun mintaqa qabul qilinguncha farq qiladi.",

  // «Источники данных» → «Отгрузки дилерам (ГП)»
  "— «Вес всего» —": "— «Вес всего» —",
  "— «Артикул/Товар» —": "— «Артикул/Товар» —",
  "— «Наименование Товара» —": "— «Наименование Товара» —",
  "Тип продажи (экспорт не входит)": "Sotuv turi (eksport kirmaydi)",
  "Вес и артикул нужны «Сверке с Linko» в «Первичке → Республика». Не выбраны — берутся столбцы с заголовками в скобках, если они есть в листе.":
    "Og'irlik va artikul «Birlamchi → Respublika»dagi «Linko bilan solishtirish» uchun kerak. Tanlanmasa — qavs ichidagi sarlavhali ustunlar olinadi, agar ular varaqda bo'lsa.",
};

export default salesReconcile;
