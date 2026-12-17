import type { Dict } from "../core";

/** «Возвраты» в карточке ТП (17.12.2026): плитка, документы возврата и «Что возвращают». Слова — как в остальных «Продажах» (qaytarish, jo'natildi). */
const salesAgentReturns: Dict = {
  "Возвраты за месяц": "Oy davomidagi qaytarishlar",
  "возвратов нет": "qaytarish yo'q",
  "{sum} сум · {pct} отгруженного": "{sum} so'm · jo'natilganning {pct}",
  "Отгружено по его заказам {shipped} кг, возвращено {kg} кг — факт ТП уже без возвратов. Подробности — в блоке «Возвраты» ниже.":
    "Uning buyurtmalari bo'yicha {shipped} kg jo'natildi, {kg} kg qaytarildi — TP fakti qaytarishlarsiz. Batafsil — quyidagi «Qaytarishlar» blokida.",
  "№ {id} от {date}": "№ {id}, {date}",
  "Из заказа": "Qaysi buyurtmadan",
  "Возврат, кг": "Qaytarish, kg",
  "Возвращено, кг": "Qaytarildi, kg",
  "Документов": "Hujjatlar",
  "Доля возврата": "Qaytarish ulushi",
  "за месяц нет": "oy davomida yo'q",
  "Документ возврата № {id}": "Qaytarish hujjati № {id}",
  "Возвратов за месяц нет": "Oy davomida qaytarish yo'q",
  "Возвраты по его продажам: принятые документы возврата Linko, где он ТП, с датой возврата в этом месяце (по отчётный день), без «Завода». Это те же строки, что вычтены из его факта: отгружено по его заказам {shipped} кг, возвращено {kg} кг ({share}), факт — разница. «Из заказа» — заказ, из которого вернули товар, и день его ввода. Клик по строке — товары документа.":
    "Uning sotuvlari bo'yicha qaytarishlar: Linkodagi qabul qilingan qaytarish hujjatlari, unda u TP, qaytarish sanasi shu oyda (hisobot kunigacha), «Zavod»siz. Bu uning faktidan ayirilgan o'sha qatorlar: uning buyurtmalari bo'yicha {shipped} kg jo'natildi, {kg} kg qaytarildi ({share}), fakt — farqi. «Qaysi buyurtmadan» — tovar qaytarilgan buyurtma va u kiritilgan kun. Qatorni bosish — hujjat tovarlari.",
  "Что возвращают": "Nima qaytariladi",
  "по товарам за месяц": "oy davomida tovarlar bo'yicha",
  "Доля возврата — возвращено ÷ отгружено этого товара по заказам ТП за месяц; товар отгружен раньше — доля больше 100% или её нет.":
    "Qaytarish ulushi — TP buyurtmalari bo'yicha oy davomida shu tovardan qaytarilgan ÷ jo'natilgan; tovar avvalroq jo'natilgan bo'lsa — ulush 100% dan ko'p yoki yo'q.",
  "документ": "hujjat",
  "документа": "hujjat",
  "документов": "hujjat",
};

export default salesAgentReturns;
