import type { Dict } from "../core";
import agents from "./agents";
import ai from "./ai";
import analytik from "./analytik";
import pulse from "./pulse";
import simulator from "./simulator";
import explore from "./explore";
import finance from "./finance";
import arrivals from "./arrivals";
import campaigns from "./campaigns";
import common from "./common";
import dashboard from "./dashboard";
import dataManager from "./dataManager";
import field from "./field";
import fieldControl from "./fieldControl";
import files from "./files";
import home from "./home";
import hr from "./hr";
import hrOrg from "./hrOrg";
import hrOrgPanel from "./hrOrgPanel";
import hrOrgHeadcount from "./hrOrgHeadcount";
import hrOrgStaffing from "./hrOrgStaffing";
import hrVacancies from "./hrVacancies";
import lib from "./lib";
import myDay from "./myDay";
import production from "./production";
import recipeCards from "./recipeCards";
import recruitment from "./recruitment";
import screening from "./screening";
import hhSearch from "./hhSearch";
import vacancyHh from "./vacancyHh";
import openResumes from "./openResumes";
import requests from "./requests";
import rights from "./rights";
import sales from "./sales";
import salesPages from "./salesPages";
import serverAi from "./serverAi";
import serverField from "./serverField";
import serverSales from "./serverSales";
import serverSettings from "./serverSettings";
import settings from "./settings";
import tasks from "./tasks";
import technologist from "./technologist";
import telegramReports from "./telegramReports";
import twin from "./twin";
import whatsNew from "./whatsNew";
import forecasts from "./forecasts";
import telegramRecipients from "./telegramRecipients";
import telegramCategoryCards from "./telegramCategoryCards";
import salesAgentDay from "./salesAgentDay";
import salesAgentRoute from "./salesAgentRoute";
import salesAgentPeriod from "./salesAgentPeriod";
import salesBattle from "./salesBattle";
import salesTajik from "./salesTajik";
import salesShipments from "./salesShipments";
import salesReconcile from "./salesReconcile";
import salesRegionsTotal from "./salesRegionsTotal";
import salesAgentReturns from "./salesAgentReturns";
import salesPlanExecution from "./salesPlanExecution";
import salesRms from "./salesRms";
import salesCalendarBasis from "./salesCalendarBasis";
import salesWorkTime from "./salesWorkTime";
import salesCategoryWeeks from "./salesCategoryWeeks";
import salesSupervisorTeam from "./salesSupervisorTeam";
import recruitmentExtra from "./recruitmentExtra";
import recruitmentKanban from "./recruitmentKanban";
import recruiterAi from "./recruiterAi";
import myDepartment from "./myDepartment";
import productionNeeds from "./productionNeeds";
import productionAlternatives from "./productionAlternatives";
import productionQuality from "./productionQuality";
import productionEvaporation from "./productionEvaporation";
import productionWaste from "./productionWaste";
import productionDashboard from "./productionDashboard";
import productionNotifications from "./productionNotifications";
import productionAccess from "./productionAccess";
import productionSettings from "./productionSettings";
import productionPlan from "./productionPlan";
import productionShifts from "./productionShifts";

/**
 * Узбекский (латиница): ключ — русский текст интерфейса. Словари по разделам, чтобы их можно было вести независимо;
 * термины «Полевого контроля» — база, разделы перекрывают её. Одинаковый русский текст в разных разделах переводится одинаково.
 */
export const uz: Dict = {
  // «Мой день» и календарь — первыми: тот же текст в словарях разделов перекрывает перевод отсюда.
  ...myDay,
  ...requests,
  // «Аналитик»: свои термины; общие слова (период, факт, план) ниже перекрывают разделы, где они уже переведены.
  ...analytik,
  // «Пульс компании» — сразу после Аналитика: общие слова ниже перекрывают его.
  ...pulse,
  // Симулятор сценариев «Аналитика»: параметры, показатели, ограничения — после Аналитика (свои значения общих слов «База», «Мощность»).
  ...simulator,
  ...explore,
  // «Финансы» (факт 1С) и страница интеграции 1С: общие слова ниже перекрывают его.
  ...finance,
  // Цифровой двойник: общие слова переведены так же, как в разделах; разделы ниже перекрывают его.
  ...twin,
  ...whatsNew,
  ...forecasts,
  ...telegramRecipients,
  ...telegramCategoryCards,
  ...salesAgentDay,
  ...salesAgentRoute,
  ...salesAgentPeriod,
  ...salesBattle,
  ...salesTajik,
  ...salesShipments,
  ...salesReconcile,
  ...salesRegionsTotal,
  ...salesAgentReturns,
  ...salesPlanExecution,
  ...salesRms,
  ...salesCalendarBasis,
  ...salesWorkTime,
  ...salesCategoryWeeks,
  // Команда супервайзера: «Моя команда», выбор команды в окне пользователя.
  ...salesSupervisorTeam,
  ...recruitmentExtra,
  ...recruitmentKanban,
  ...recruiterAi,
  ...production,
  // «Технолог» — после производства: его термины (замес, этап, брак) перекрывают общие.
  ...technologist,
  // Список техкарт с фото продукта.
  ...recipeCards,
  // Поставки (приезд машины, качество до склада, приёмка) и главная по ролям.
  ...arrivals,
  // Права пользователя в разделах отделов и настройках.
  ...rights,
  ...fieldControl,
  // Тексты сервера (ошибки, пояснения, подписи) — переводятся по ключу или шаблону; словари интерфейса ниже перекрывают их.
  ...serverSales,
  ...serverField,
  ...serverAi,
  ...serverSettings,
  ...hr,
  ...hrOrg,
  ...hrOrgPanel,
  // «Численность по регионам»: план и факт ТП и СВР, ввод факта РМ.
  ...hrOrgHeadcount,
  // «Штат и норматив»: норматив и ставки штатки по участкам, «+ ставка», агенты по факту из Linko.
  ...hrOrgStaffing,
  ...hrVacancies,
  // «Мой отдел» и заявки на увольнение.
  ...myDepartment,
  // «Производство → Смены» (этап 3) — раньше «Плана»: его короткий шаблон «Смена {n}» иначе перехватывает тексты смен («Смена открыта: …»).
  ...productionShifts,
  ...productionNeeds,
  ...productionAlternatives,
  ...productionQuality,
  ...productionEvaporation,
  ...productionWaste,
  ...productionDashboard,
  // Уведомления производства (этап 10) — до «Плана»: его «Смена {n}» перехватил бы «Смена SHF-… открыта: …».
  ...productionNotifications,
  // Права производства (этап 11): роли, сотрудники цеха, отказы по цеху — до плана, чтобы «Смена {n}»/«План {…}» не перехватывали.
  ...productionSettings,
  ...productionAccess,
  // «Производство → План»: недельный план цехов, дневные задания, смены, предложения мастеров.
  ...productionPlan,
  ...recruitment,
  ...screening,
  ...hhSearch,
  ...vacancyHh,
  // «Открытые резюме»: поиск по резюме, «Сохранённые», «Комментарий», первичный звонок HH.
  ...openResumes,
  ...agents,
  ...lib,
  ...common,
  ...home,
  ...dashboard,
  ...tasks,
  ...files,
  ...ai,
  ...dataManager,
  ...campaigns,
  ...telegramReports,
  ...settings,
  ...sales,
  ...salesPages,
  ...field,
};
