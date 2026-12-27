"use client";

import { useEffect, useRef, useState } from "react";
import { Loader2, MessageSquareText, Pencil } from "lucide-react";
import { button, primary } from "@/components/ai/form";
import { textarea } from "@/components/recruitment/ui";
import { useT } from "@/i18n/client";
import { commentMeta, COMMENT_MAX } from "@/lib/open-resumes";
import { openResumesApi, type CommentView } from "@/lib/open-resumes-api";

export type CandidateCommentValue = { text: string | null; updatedAt: string | null; updatedBy: string | null };

/**
 * «Заметка о кандидате» (21.12.2026, до 28.12 — «Комментарий»): одно общее поле карточки кандидата (Candidate.Notes) — его учитывает AI при
 * оценке, сюда же AI-рекрутер дописывает, что выяснил. Обсуждение сотрудников — лента «Комментарии» (CandidateComments). Пишет HR с правом
 * «Подбор персонала: управление» — PUT api/hr/recruitment/candidates/{id}/comment, сервер пишет журнал «было → стало»; остальные видят текст и
 * «кто и когда изменил».
 *
 * candidateId — кандидат. canEdit — можно ли править (не задано — как ответил сервер: CommentView.canEdit). value — уже известный комментарий
 * (строка списка, карточка): без него компонент сам загружает GET …/comment. compact — для строк списка и боковой панели: без заголовка, текст
 * мельче, длинный — в три строки с «Показать полностью». onSaved — после сохранения (обновить строку списка или карточку).
 */
export function CandidateComment({
  candidateId,
  canEdit,
  value,
  compact = false,
  onSaved,
}: {
  candidateId: string;
  canEdit?: boolean;
  value?: CandidateCommentValue;
  compact?: boolean;
  onSaved?: (view: CommentView) => void;
}) {
  const t = useT();
  const [view, setView] = useState<CandidateCommentValue | null>(value ?? null);
  const [serverCanEdit, setServerCanEdit] = useState<boolean | null>(null);
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [expanded, setExpanded] = useState(false);
  const area = useRef<HTMLTextAreaElement>(null);

  // Пришло новое значение снаружи (другая строка, обновили карточку) — показываем его; правка не сбрасывается.
  const text = value?.text ?? null;
  const updatedAt = value?.updatedAt ?? null;
  const updatedBy = value?.updatedBy ?? null;
  const given = value !== undefined;
  useEffect(() => {
    if (given) setView({ text, updatedAt, updatedBy });
  }, [given, text, updatedAt, updatedBy]);

  // Значение не передали — загружаем сами (панель диалогов Telegram, Kanban).
  useEffect(() => {
    if (given) return;
    let alive = true;
    setView(null);
    setError(null);
    openResumesApi.comment(candidateId).then(
      (v) => {
        if (!alive) return;
        setView({ text: v.text, updatedAt: v.updatedAt, updatedBy: v.updatedBy });
        setServerCanEdit(v.canEdit);
      },
      (e: Error) => alive && setError(e.message),
    );
    return () => {
      alive = false;
    };
  }, [candidateId, given]);

  useEffect(() => {
    if (editing) area.current?.focus();
  }, [editing]);

  const editable = canEdit ?? serverCanEdit ?? false;
  const start = () => {
    setDraft(view?.text ?? "");
    setError(null);
    setEditing(true);
  };
  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const saved = await openResumesApi.saveComment(candidateId, draft.trim() === "" ? null : draft);
      setView({ text: saved.text, updatedAt: saved.updatedAt, updatedBy: saved.updatedBy });
      setServerCanEdit(saved.canEdit);
      setEditing(false);
      onSaved?.(saved);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const meta = view ? commentMeta(view.updatedAt, view.updatedBy) : null;
  const long = (view?.text?.length ?? 0) > 180 || (view?.text?.split("\n").length ?? 0) > 3;

  return (
    <div className={compact ? "text-xs" : "text-sm"}>
      {!compact && (
        <div className="mb-1.5 flex items-center gap-2">
          <MessageSquareText className="size-4 text-ink-3" aria-hidden />
          <span className="font-semibold text-ink">{t("Заметка о кандидате")}</span>
        </div>
      )}
      {!compact && !editing && <p className="mb-1.5 text-xs text-ink-3">{t("Заметку учитывает AI при оценке; сюда же AI-рекрутер дописывает, что выяснил.")}</p>}
      {editing ? (
        <div className="space-y-2">
          <textarea
            ref={area}
            className={`${textarea} ${compact ? "min-h-16 text-xs" : ""}`}
            value={draft}
            maxLength={COMMENT_MAX}
            aria-label={t("Заметка о кандидате")}
            placeholder={t("Главное о кандидате: опыт, ожидания, ограничения")}
            onChange={(e) => setDraft(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Escape") setEditing(false);
              if (e.key === "Enter" && (e.metaKey || e.ctrlKey) && !busy) void save();
            }}
          />
          <div className="flex flex-wrap items-center gap-2">
            <button type="button" className={primary} disabled={busy || draft === (view?.text ?? "")} onClick={() => void save()}>
              {busy && <Loader2 className="size-4 animate-spin" />}
              {t("Сохранить")}
            </button>
            <button type="button" className={button} disabled={busy} onClick={() => setEditing(false)}>
              {t("Отмена")}
            </button>
            <span className="ml-auto text-[11px] text-ink-3">
              {draft.length} / {COMMENT_MAX}
            </span>
          </div>
        </div>
      ) : view === null ? (
        error ? null : <span className="text-ink-3">{t("Загрузка…")}</span>
      ) : (
        <div className="group">
          {view.text ? (
            <p className={`whitespace-pre-line break-words text-ink-2 ${long && !expanded ? "line-clamp-3" : ""}`}>{view.text}</p>
          ) : (
            <p className="text-ink-3">{t("Заметки нет")}</p>
          )}
          <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1">
            {long && (
              <button type="button" className="text-[11px] font-medium text-accent-strong hover:underline" onClick={() => setExpanded(!expanded)}>
                {t(expanded ? "Свернуть" : "Показать полностью")}
              </button>
            )}
            {meta && <span className="text-[11px] text-ink-3">{t(meta.key, meta.vars)}</span>}
            {editable && (
              <button
                type="button"
                className="inline-flex items-center gap-1 text-[11px] font-medium text-accent-strong hover:underline"
                onClick={start}
              >
                <Pencil className="size-3" aria-hidden />
                {t(view.text ? "Изменить заметку" : "Добавить заметку")}
              </button>
            )}
          </div>
        </div>
      )}
      {error && <p className="mt-2 rounded-lg bg-bad-soft px-3 py-2 text-xs text-bad">{t(error)}</p>}
    </div>
  );
}
