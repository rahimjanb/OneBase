"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { Loader2, MessageSquareText, Pencil, Plus, Trash2 } from "lucide-react";
import { button, primary } from "@/components/ai/form";
import { ErrorText, textarea, useAction } from "@/components/recruitment/ui";
import { useT } from "@/i18n/client";
import { COMMENT_MAX, feedSummary } from "@/lib/open-resumes";
import { openResumesApi, type LastComment } from "@/lib/open-resumes-api";
import { kanbanApi, type KanbanComment } from "@/lib/recruitment-kanban";

export type FeedPreview = { count: number; last: LastComment | null };

const when = (iso: string) =>
  new Date(iso).toLocaleString("ru-RU", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit", timeZone: "Asia/Tashkent" });

/**
 * «Комментарии» к кандидату (28.12.2026): лента сотрудников — сколько угодно записей, у каждой автор и время. Лента одна у человека: те же
 * комментарии в «Открытых резюме», карточке кандидата, панели диалога и на доске подбора (написанные на доске — с вакансией). Кандидату и AI
 * не уходят. Писать — всем, кто видит подбор; править и удалять — автору или HR с правом «управление» (canEdit от сервера).
 *
 * candidateId — кандидат. applicationId — карточка доски: лента та же, новый комментарий — к этой заявке. preview — уже известное из строки
 * списка (сколько и последний): лента не грузится, пока не нажали «Все комментарии» или не добавили новый. compact — для строк и боковых
 * панелей: без заголовка, поле ввода — по кнопке. onChange — после добавления, правки или удаления (обновить строку списка).
 */
export function CandidateComments({
  candidateId,
  applicationId,
  preview,
  compact = false,
  onChange,
}: {
  candidateId?: string;
  applicationId?: string;
  preview?: FeedPreview;
  compact?: boolean;
  onChange?: (summary: FeedPreview) => void;
}) {
  const t = useT();
  const [rows, setRows] = useState<KanbanComment[] | null>(null);
  const [open, setOpen] = useState(!preview);
  const [writing, setWriting] = useState(!compact);
  const [text, setText] = useState("");
  const [editing, setEditing] = useState<{ id: string; text: string } | null>(null);
  const { busy, error, setError, run } = useAction();
  const area = useRef<HTMLTextAreaElement>(null);
  const key = applicationId ?? candidateId ?? "";

  // Другой кандидат (строка списка, карточка доски) — лента заново; с preview — снова свёрнута до «последнего».
  useEffect(() => {
    setRows(null);
    setOpen(!preview);
    setEditing(null);
    setText("");
    setWriting(!compact);
    // preview намеренно не в зависимостях: новое значение того же кандидата приходит после наших же изменений.
  }, [key, compact]);

  useEffect(() => {
    if (!open || rows !== null || !key) return;
    let alive = true;
    (applicationId ? kanbanApi.comments(applicationId) : openResumesApi.comments(candidateId!)).then(
      (list) => alive && setRows(list),
      (e: Error) => alive && setError(e.message),
    );
    return () => {
      alive = false;
    };
  }, [open, rows, key, applicationId, candidateId, setError]);

  useEffect(() => {
    if (writing && compact) area.current?.focus();
  }, [writing, compact]);

  const apply = useCallback(
    (list: KanbanComment[]) => {
      setRows(list);
      setOpen(true);
      onChange?.(feedSummary(list));
    },
    [onChange],
  );

  const add = () =>
    run("add", async () => {
      const value = text.trim();
      apply(await (applicationId ? kanbanApi.addComment(applicationId, value) : openResumesApi.addComment(candidateId!, value)));
      setText("");
      if (compact) setWriting(false);
    });

  const collapsed = preview !== undefined && !open;
  const count = rows ? rows.filter((r) => !r.deleted).length : (preview?.count ?? 0);

  return (
    <div className={compact ? "text-xs" : "text-sm"}>
      {!compact && (
        <div className="mb-2 flex items-center gap-2">
          <MessageSquareText className="size-4 text-ink-3" aria-hidden />
          <span className="font-semibold text-ink">{t("Комментарии")}</span>
          {count > 0 && <span className="text-xs tabular-nums text-ink-3">{count}</span>}
        </div>
      )}

      {collapsed ? (
        preview!.last ? (
          <div className="space-y-1.5">
            <Item author={preview!.last.author} at={preview!.last.at} vacancy={preview!.last.vacancy} text={preview!.last.text} compact={compact} />
            {preview!.count > 1 && (
              <button type="button" className="text-[11px] font-medium text-accent-strong hover:underline" onClick={() => setOpen(true)}>
                {t("Все комментарии ({n})", { n: preview!.count })}
              </button>
            )}
          </div>
        ) : (
          <p className="text-ink-3">{t("Комментариев пока нет.")}</p>
        )
      ) : rows === null ? (
        error ? null : <p className="text-ink-3">{t("Загрузка…")}</p>
      ) : (
        <div className="space-y-1.5">
          {rows.length === 0 && <p className="text-ink-3">{t("Комментариев пока нет.")}</p>}
          {rows.map((c) =>
            editing?.id === c.id ? (
              <div key={c.id} className="space-y-2 rounded-lg border border-line bg-surface p-2">
                <textarea
                  className={`${textarea} ${compact ? "min-h-16 text-xs" : ""}`}
                  rows={3}
                  value={editing.text}
                  maxLength={COMMENT_MAX}
                  aria-label={t("Изменить")}
                  onChange={(e) => setEditing({ id: c.id, text: e.target.value })}
                  onKeyDown={(e) => {
                    if (e.key === "Escape") setEditing(null);
                  }}
                />
                <div className="flex justify-end gap-2">
                  <button type="button" className={button} onClick={() => setEditing(null)}>
                    {t("Отмена")}
                  </button>
                  <button
                    type="button"
                    className={primary}
                    disabled={busy !== null || !editing.text.trim() || editing.text.trim() === c.text}
                    onClick={() =>
                      run("edit", async () => {
                        apply(await kanbanApi.editComment(c.id, editing.text.trim()));
                        setEditing(null);
                      })
                    }
                  >
                    {busy === "edit" && <Loader2 className="size-4 animate-spin" />}
                    {t("Сохранить")}
                  </button>
                </div>
              </div>
            ) : (
              <Item
                key={c.id}
                author={c.author}
                at={c.createdAt}
                vacancy={c.vacancy ?? null}
                text={c.text}
                edited={c.edits > 0}
                deleted={c.deleted}
                compact={compact}
                actions={
                  c.canEdit && !editing ? (
                    <span className="ml-auto flex gap-0.5">
                      <button type="button" className="rounded p-1 hover:bg-muted" aria-label={t("Изменить")} title={t("Изменить")} onClick={() => setEditing({ id: c.id, text: c.text })}>
                        <Pencil className="size-3.5" />
                      </button>
                      <button
                        type="button"
                        className="rounded p-1 hover:bg-muted"
                        aria-label={t("Удалить")}
                        title={t("Удалить")}
                        disabled={busy !== null}
                        onClick={() => run("delete", async () => apply(await kanbanApi.deleteComment(c.id)))}
                      >
                        <Trash2 className="size-3.5" />
                      </button>
                    </span>
                  ) : null
                }
              />
            ),
          )}
          {preview !== undefined && (
            <button type="button" className="text-[11px] font-medium text-accent-strong hover:underline" onClick={() => setOpen(false)}>
              {t("Свернуть")}
            </button>
          )}
        </div>
      )}

      {writing ? (
        <div className="mt-2 space-y-2">
          <textarea
            ref={area}
            className={`${textarea} ${compact ? "min-h-16 text-xs" : ""}`}
            rows={compact ? 2 : 3}
            value={text}
            maxLength={COMMENT_MAX}
            aria-label={t("Новый комментарий")}
            placeholder={t("Что важно знать о кандидате другим сотрудникам")}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Escape" && compact) setWriting(false);
              if (e.key === "Enter" && (e.metaKey || e.ctrlKey) && text.trim() && busy === null) void add();
            }}
          />
          <div className="flex flex-wrap items-center gap-2">
            <button type="button" className={primary} disabled={busy !== null || !text.trim()} onClick={() => void add()}>
              {busy === "add" && <Loader2 className="size-4 animate-spin" />}
              {t("Добавить комментарий")}
            </button>
            {compact && (
              <button type="button" className={button} disabled={busy !== null} onClick={() => setWriting(false)}>
                {t("Отмена")}
              </button>
            )}
            {text.length > COMMENT_MAX - 400 && (
              <span className="ml-auto text-[11px] tabular-nums text-ink-3">
                {text.length} / {COMMENT_MAX}
              </span>
            )}
          </div>
        </div>
      ) : (
        <button
          type="button"
          className="mt-1.5 inline-flex items-center gap-1 text-[11px] font-medium text-accent-strong hover:underline"
          onClick={() => setWriting(true)}
        >
          <Plus className="size-3" aria-hidden />
          {t("Добавить комментарий")}
        </button>
      )}
      {!compact && <p className="mt-2 text-xs text-ink-3">{t("Комментарии видят только сотрудники — кандидату и AI они не уходят.")}</p>}
      <ErrorText error={error} />
    </div>
  );
}

function Item({
  author,
  at,
  vacancy,
  text,
  edited = false,
  deleted = false,
  compact,
  actions,
}: {
  author: string;
  at: string;
  vacancy: string | null;
  text: string;
  edited?: boolean;
  deleted?: boolean;
  compact: boolean;
  actions?: React.ReactNode;
}) {
  const t = useT();
  const [expanded, setExpanded] = useState(false);
  const long = text.length > 220 || text.split("\n").length > 4;
  return (
    <div className={`rounded-lg border border-line bg-surface ${compact ? "px-2 py-1.5" : "px-3 py-2"}`}>
      <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[11px] text-ink-3">
        <span className="font-medium text-ink-2">{author}</span>
        <span className="tabular-nums">{when(at)}</span>
        {vacancy && <span className="rounded bg-muted px-1.5 py-px text-ink-2">{t("по вакансии «{vacancy}»", { vacancy })}</span>}
        {edited && !deleted && <span>· {t("изменён")}</span>}
        {actions}
      </div>
      {deleted ? (
        <p className="mt-0.5 italic text-ink-3">{t("Комментарий удалён")}</p>
      ) : (
        <>
          <p className={`mt-0.5 whitespace-pre-line break-words text-ink ${long && !expanded ? "line-clamp-4" : ""}`}>{text}</p>
          {long && (
            <button type="button" className="text-[11px] font-medium text-accent-strong hover:underline" onClick={() => setExpanded(!expanded)}>
              {t(expanded ? "Свернуть" : "Показать полностью")}
            </button>
          )}
        </>
      )}
    </div>
  );
}
