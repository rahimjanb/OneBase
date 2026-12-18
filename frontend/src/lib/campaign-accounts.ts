// Аккаунты рассылки галочками: основной (из его диалогов выбираются получатели, через него тест) и дополнительные — каждый отмеченный
// отправляет всем получателям со своего номера. Без зависимостей: node --test src/lib/campaign-accounts.test.mjs.

/** Выбор аккаунтов галочками: основной и дополнительные (без основного, без повторов). */
export type AccountChoice = { primary: string; extras: string[] };

/**
 * Галочка аккаунта. Отметили — аккаунт становится дополнительным (или основным, если основного нет). Сняли дополнительный — убран;
 * сняли основной — основным становится первый дополнительный; единственный аккаунт снять нельзя (минимум один).
 */
export function toggleAccount(choice: AccountChoice, id: string): AccountChoice {
  if (!choice.primary) return { primary: id, extras: [] };
  if (id === choice.primary) {
    if (choice.extras.length === 0) return choice;
    return { primary: choice.extras[0], extras: choice.extras.slice(1) };
  }
  if (choice.extras.includes(id)) return { ...choice, extras: choice.extras.filter((x) => x !== id) };
  return { ...choice, extras: [...choice.extras, id] };
}

/** «Сделать основным»: прежний основной становится первым дополнительным. */
export function makePrimary(choice: AccountChoice, id: string): AccountChoice {
  if (id === choice.primary) return choice;
  return { primary: id, extras: [choice.primary, ...choice.extras.filter((x) => x !== id)].filter(Boolean) };
}

/** Аккаунты рассылки по порядку (основной первым) — для списка и подписи; у прежнего ответа без accounts — только основной. */
export const accountNames = (c: { accountName: string; accounts?: { name: string }[] | null }) =>
  c.accounts && c.accounts.length > 0 ? c.accounts.map((a) => a.name) : [c.accountName];
