// «Продажи → Ассортимент → Неделя к неделе по категориям» (components/sales/CategoryWeeks.tsx).
const salesCategoryWeeks: Record<string, string> = {
  "Неделя к неделе по категориям": "Toifalar bo'yicha hafta va hafta",
  "АКБ, объём, сумма и заказы — к прошлой неделе": "AKB, hajm, summa va buyurtmalar — o'tgan haftaga nisbatan",
  "к {range}": "{range} ga nisbatan",
  "Неделя идёт: данные по {date}. Сравнение — с теми же днями прошлой недели ({range}). Заказы «у курьера» войдут после доставки — последние дни пока ниже.":
    "Hafta davom etmoqda: ma'lumotlar {date} gacha. Taqqoslash — o'tgan haftaning shu kunlari bilan ({range}). «Kuryerda»gi buyurtmalar yetkazilgandan keyin kiradi — oxirgi kunlar hozircha pastroq.",
  "Категорий в настройках продаж нет": "Savdo sozlamalarida toifalar yo'q",
  "Прошлая": "O'tgan",
  "было 0": "avval 0",
  "Неделя — с понедельника по воскресенье, даты продажи — как во «Вторичке» (заказы минус возвраты). АКБ — точки с покупкой категории (чистый вес больше нуля), заказы — разные заказы, возвраты заказами не считаются. В строке «Все категории» точка и заказ с несколькими категориями считаются один раз — это не сумма строк. Регионы-каналы («Урикзор», «Сети») и товары вне категорий не входят — как в карточках категорий.":
    "Hafta — dushanbadan yakshanbagacha, sotuv sanalari — «Ikkilamchi»dagidek (buyurtmalar minus qaytarishlar). AKB — toifadan xarid qilgan nuqtalar (sof og'irlik noldan katta), buyurtmalar — turli buyurtmalar, qaytarishlar buyurtma hisoblanmaydi. «Barcha toifalar» qatorida bir nechta toifali nuqta va buyurtma bir marta hisoblanadi — bu qatorlar yig'indisi emas. Kanal-mintaqalar («Урикзор», «Сети») va toifadan tashqari tovarlar kirmaydi — toifa kartochkalaridagidek.",
};

export default salesCategoryWeeks;
