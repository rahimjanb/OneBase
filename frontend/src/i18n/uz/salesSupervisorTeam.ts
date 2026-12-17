import type { Dict } from "../core";

/**
 * Команда супервайзера продаж: страница «Продажи → Моя команда» (app/(app)/sales/team), выбор команды в окне пользователя
 * (components/settings/SalesTeamPicker.tsx), подписи «ТП команды» в «Аналитике за период» и сообщения сервера о команде.
 */
const dict: Dict = {
  // Страница «Моя команда»
  "Моя команда · Продажи": "Mening jamoam · Savdo",
  "ТП, отмеченные в настройках пользователя": "Foydalanuvchi sozlamalarida belgilangan TPlar",
  "все ТП ваших регионов": "hududlaringizdagi barcha TPlar",
  "продажах команды": "jamoa savdosida",
  "Ваш KPI супервайзера — план и факт по расчёту Linko": "Supervayzer sifatidagi KPI'ingiz — Linko hisobi bo'yicha reja va fakt",
  "план — сумма планов {agents} ТП команды из Linko, факт к плану — их продажи": "reja — Linko'dagi {agents} ta jamoa TPsi rejalari yig'indisi, rejaga nisbatan fakt — ularning savdosi",
  "у ТП команды нет плана в кг в Linko": "jamoa TPlarida Linko'da kg bo'yicha reja yo'q",

  // «Аналитика за период» по команде
  "Посещённые точки, где в день визита ТП команды взял заказ": "Jamoa TPsi tashrif kuni buyurtma olgan tashrif buyurilgan nuqtalar",
  "За период ТП команды не взяли ни одного заказа.": "Davr mobaynida jamoa TPlari birorta ham buyurtma olmadi.",
  "точки, закреплённые в Linko за ТП команды": "Linko'da jamoa TPlariga biriktirilgan nuqtalar",
  "ТП команды взял заказ; из базы {n}": "jamoa TPsi buyurtma olgan; bazadan {n}",

  // Окно пользователя: команда супервайзера
  "Команда супервайзера": "Supervayzer jamoasi",
  "Не отмечено ни одного ТП — супервайзер видит всех ТП своих регионов. Отмеченные — видит только их: их продажи, точки и KPI; регионы целиком ему закрыты. Главная страница супервайзера — «Моя команда».":
    "Birorta TP belgilanmagan bo'lsa — supervayzer o'z hududlaridagi barcha TPlarni ko'radi. Belgilanganlar bo'lsa — faqat ularni ko'radi: ularning savdosi, nuqtalari va KPI; hududlar to'liq unga yopiq. Supervayzerning bosh sahifasi — «Mening jamoam».",
  "Супервайзер в Linko": "Linko'dagi supervayzer",
  "— не выбран (без своего KPI) —": "— tanlanmagan (o'z KPI'siz) —",
  "По нему — свой KPI супервайзера из Linko на странице «Моя команда».": "U bo'yicha — «Mening jamoam» sahifasida Linko'dagi supervayzerning o'z KPI'si.",
  "Сначала выберите регионы супервайзера — ТП показываются по ним.": "Avval supervayzer hududlarini tanlang — TPlar ular bo'yicha ko'rsatiladi.",
  "СВР: {names}": "SVR: {names}",
  "все ТП региона": "hududning barcha TPlari",
  "Отмечены вне выбранных регионов": "Tanlangan hududlardan tashqarida belgilanganlar",
  "ТП не отмечены — все ТП регионов супервайзера": "TPlar belgilanmagan — supervayzer hududlarining barcha TPlari",
  "Отмечено ТП: {n}": "Belgilangan TPlar: {n}",
  "Не удалось загрузить команду супервайзера: {error}": "Supervayzer jamoasini yuklab bo'lmadi: {error}",
  "При сохранении окна команда и сотрудник Linko останутся прежними.": "Oyna saqlanganda jamoa va Linko xodimi avvalgidek qoladi.",

  // Сообщения сервера
  "Сотрудник Linko не найден — обновите страницу.": "Linko xodimi topilmadi — sahifani yangilang.",
  "Этот сотрудник Linko уже закреплён за пользователем «{name}».": "Bu Linko xodimi allaqachon «{name}» foydalanuvchisiga biriktirilgan.",
  "ТП команды не найден в Linko — обновите страницу.": "Jamoa TPsi Linko'da topilmadi — sahifani yangilang.",
  "В команде супервайзера — не больше 200 ТП.": "Supervayzer jamoasida — 200 tadan ortiq TP bo'lmasin.",
};

export default dict;
