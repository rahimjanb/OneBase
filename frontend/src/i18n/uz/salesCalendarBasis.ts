import type { Dict } from "../core";

/** Календарь месяца (по регионам и по ТП): переключатель «Доставлено / Заявки» (17.12). */
const salesCalendarBasis: Dict = {
  // «Доставлено» и «Заявки» уже есть в словарях (salesBattle, requests).
  "Основа календаря": "Taqvim asosi",
  "Продажи месяца по дню приёмки заказа, как факт «Вторички»": "Oy savdosi buyurtma qabul qilingan kun bo'yicha, «Ikkilamchi» fakti kabi",
  "Заказы, введённые ТП в этот день, кроме отменённых": "TP shu kuni kiritgan buyurtmalar, bekor qilinganlardan tashqari",
  "заявки по дню ввода": "buyurtmalar kiritilgan kun bo'yicha",
  "Прочие заявки": "Boshqa buyurtmalar",
  " Под регионом — его ТП (как в «Команде ТП» региона) и «Прочие заявки» — без ТП и не ТП: кг и деньги ТП в сумме равны строке региона, АКБ — нет: точку могут обслуживать двое.":
    " Mintaqa ostida — uning TPlari (mintaqaning «TP jamoasi»dagidek) va «Boshqa buyurtmalar» — TPsiz va TP bo'lmaganlar: TPlarning kg va puli yig'indisi mintaqa qatoriga teng, AKB esa yo'q: nuqtaga ikki kishi xizmat qilishi mumkin.",
  " Заявки — заказы, которые ТП ввели в этот день, кроме отменённых: доставленные, у курьера и не доставленные; возвраты не вычитаются. Поэтому итог заявок не равен продажам: не доставленные и ещё не доставленные заказы в продажи не входят, а заказ прошлого месяца, доставленный в этом, — входит в продажи этого месяца.":
    " Buyurtmalar — TP shu kuni kiritgan buyurtmalar, bekor qilinganlardan tashqari: yetkazilgan, kuryerdagi va yetkazilmagan; qaytarishlar ayirilmaydi. Shuning uchun buyurtmalar jami savdoga teng emas: yetkazilmagan va hali yetkazilmagan buyurtmalar savdoga kirmaydi, o'tgan oyda kiritilib shu oyda yetkazilgan buyurtma esa shu oy savdosiga kiradi.",
  " Доставлено — продажи месяца по дню приёмки заказа (как факт «Вторички»), возвраты вычитаются в день возврата.":
    " Yetkazilgan — oy savdosi buyurtma qabul qilingan kun bo'yicha («Ikkilamchi» fakti kabi), qaytarishlar qaytarilgan kuni ayiriladi.",
  // «Как считается».
  "«Доставлено / Заявки»": "«Yetkazilgan / Buyurtmalar»",
  "над календарём месяца выбирает, что в клетках. «Доставлено» (по умолчанию) — продажи по дню приёмки заказа, как факт месяца, возвраты вычитаются. «Заявки» — заказы, которые ТП ввели в этот день, кроме отменённых: доставленные, у курьера и не доставленные, без возвратов (статусы — настройка Sales:OrderedStatuses). Строки, меры и итог — те же; выбор хранится в адресе (basis=orders) и переносится стрелкой → на страницу региона.":
    "oy taqvimi ustida kataklarda nima bo'lishini tanlaydi. «Yetkazilgan» (odatiy) — buyurtma qabul qilingan kun bo'yicha savdo, oy fakti kabi, qaytarishlar ayiriladi. «Buyurtmalar» — TP shu kuni kiritgan buyurtmalar, bekor qilinganlardan tashqari: yetkazilgan, kuryerdagi va yetkazilmagan, qaytarishlarsiz (statuslar — Sales:OrderedStatuses sozlamasi). Qatorlar, o'lchovlar va jami — o'sha; tanlov manzilda saqlanadi (basis=orders) va → strelkasi bilan mintaqa sahifasiga o'tadi.",
};

export default salesCalendarBasis;
