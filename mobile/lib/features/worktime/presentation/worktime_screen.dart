import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:lucide_icons_flutter/lucide_icons.dart';

import '../../../app/theme/tokens.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/auth/auth_controller.dart';
import '../../../core/core_providers.dart';
import '../../../core/errors/app_failure.dart';
import '../../../shared/extensions/context_ext.dart';
import '../../../shared/widgets/ob_app_bar.dart';
import '../../../shared/widgets/ob_card.dart';
import '../../../shared/widgets/pills.dart';
import '../../../shared/widgets/states.dart';
import '../../dashboard/domain/home_view.dart';
import '../data/worktime_models.dart';
import 'worktime_providers.dart';

/// Путь экрана в приложении (ветка «Главная»).
const workTimeRoute = '/home/worktime';

Tone workStatusTone(String status) => switch (status) {
      'not_started' || 'absent' => Tone.bad,
      'no_end' => Tone.warn,
      'finished' => Tone.ok,
      'working' || 'day_off_work' => Tone.accent,
      _ => Tone.neutral,
    };

/// Нет связи с сервером.
bool _offline(Object error) => switch (AppFailure.from(error).kind) {
      ApiErrorKind.network || ApiErrorKind.timeout => true,
      _ => false,
    };

String _dmy(String d) => d.length < 10 ? d : '${d.substring(8, 10)}.${d.substring(5, 7)}.${d.substring(0, 4)}';

/// «Рабочее время»: торговому представителю — «Мой рабочий график» (начало и окончание дня — по визитам Linko), руководителю — день по ТП
/// его охвата (только просмотр; графики и исправления — в веб-версии).
class WorkTimeScreen extends ConsumerWidget {
  const WorkTimeScreen({super.key, this.date, this.agent});

  final String? date;
  final String? agent;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final profile = ref.watch(currentProfileProvider);
    if (isSalesAgent(profile)) return const _MyWorkTime();
    return _TeamDay(initialDate: date, agent: agent);
  }
}

// ───────────── Торговый представитель ─────────────

class _MyWorkTime extends ConsumerWidget {
  const _MyWorkTime();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = context.l10n;
    final view = ref.watch(myWorkTimeProvider);
    final v = view.value;
    return ObPage(
      title: l.wtTitle,
      onRefresh: () async {
        ref.invalidate(myWorkTimeProvider);
        await ref.read(myWorkTimeProvider.future).catchError((Object _) => v!);
      },
      slivers: [
        SliverList.list(children: [
          const WorkTodayCard(),
          if (v != null) ...[
            const SizedBox(height: ObSpace.block),
            _SectionTitle(l.wtMonth),
            _TotalsGrid(v.totals),
            const SizedBox(height: ObSpace.block),
            _WeekCard(v.current),
            const SizedBox(height: ObSpace.block),
            _LateCard(v.days),
            const SizedBox(height: ObSpace.block),
            _WorkedCard(v.days),
          ],
          const SizedBox(height: 24),
        ]),
      ],
    );
  }
}

/// Сегодня ТП: смена, факт начала и окончания (первый и последний визит Linko), опоздание, сколько осталось, статус. Кнопок нет. Используется
/// и на главной.
class WorkTodayCard extends ConsumerWidget {
  const WorkTodayCard({super.key, this.onHome = false});

  /// На главной: заголовок «Рабочий день» и переход к полному экрану.
  final bool onHome;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = context.l10n;
    final c = context.ob;
    final view = ref.watch(myWorkTimeProvider);
    final today = tashkentToday(ref.watch(clockProvider)());
    final v = view.value;
    final d = v?.today;

    Widget mark(String label, WorkMark? m, {String? lastLinko}) => Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(label, style: TextStyle(fontSize: 12, color: c.ink3)),
            const SizedBox(height: 2),
            if (m != null) ...[
              Text(m.time, style: TextStyle(fontSize: 17, fontWeight: FontWeight.w700, color: c.ink, fontFeatures: const [FontFeature.tabularFigures()])),
              Text(workSourceLabel(m.source, l), style: TextStyle(fontSize: 11, color: c.ink3)),
            ] else if (lastLinko != null)
              Text(l.wtLastVisit(lastLinko), style: TextStyle(fontSize: 12, color: c.ink3))
            else
              Text('—', style: TextStyle(fontSize: 17, color: c.ink3)),
          ],
        );

    return ObCard(
      onTap: onHome ? () => context.push(workTimeRoute) : null,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(children: [
            const IconTile(icon: LucideIcons.alarmClock, tone: Tone.accent, size: 36, radius: 10),
            const SizedBox(width: 12),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(onHome ? l.wtHomeTitle : l.wtToday(_dmy(today)), style: TextStyle(fontSize: 16, fontWeight: FontWeight.w700, color: c.ink)),
                if (d != null)
                  Text(
                    '${l.wtShift}: ${workPlanText(d, l)}${d.breakTime != null ? ' · ${l.wtBreak(d.breakTime!)}' : ''}${d.planBasis == 'override' ? ' · ${l.wtOverride}' : ''}',
                    style: TextStyle(fontSize: 13, color: c.ink2),
                  ),
              ]),
            ),
            if (d != null) SoftBadge(label: workStatusLabel(d.status, l), tone: workStatusTone(d.status)),
          ]),
          if (view.isLoading && v == null) ...[
            const SizedBox(height: 16),
            const LinearProgressIndicator(minHeight: 2),
          ],
          if (view.hasError && v == null) ...[
            const SizedBox(height: 12),
            Text(_offline(view.error!) ? l.wtOffline : AppFailure.from(view.error!).describe(l), style: TextStyle(fontSize: 13, color: c.ink2)),
          ],
          if (v != null && v.current == null && d?.planBasis == 'none') ...[
            const SizedBox(height: 10),
            Text(l.wtNoSchedule, style: TextStyle(fontSize: 13, color: c.warn)),
          ],
          const SizedBox(height: 14),
          Row(children: [
            Expanded(child: mark(l.wtFactStart, d?.start)),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(l.wtLate, style: TextStyle(fontSize: 12, color: c.ink3)),
                const SizedBox(height: 2),
                Text(
                  d == null ? '—' : workLateText(d, l),
                  style: TextStyle(
                    fontSize: 17,
                    fontWeight: FontWeight.w700,
                    color: d != null && ((d.lateMinutes ?? 0) > 0 || d.status == 'not_started') ? c.bad : c.ink,
                  ),
                ),
              ]),
            ),
            Expanded(child: mark(l.wtFactEnd, d?.end, lastLinko: d?.lastLinkoMark)),
          ]),
          if (d != null && (d.status == 'working' || d.status == 'upcoming' || d.status == 'not_started') && d.remainingMinutes != null) ...[
            const SizedBox(height: 10),
            Text('${l.wtRemaining}: ${workDuration(d.remainingMinutes, l)}', style: TextStyle(fontSize: 13, color: c.ink2)),
          ],
          if (d != null && ((d.earlyLeaveMinutes ?? 0) > 0 || (d.overtimeMinutes ?? 0) > 0)) ...[
            const SizedBox(height: 8),
            Wrap(spacing: 6, runSpacing: 6, children: [
              if ((d.earlyLeaveMinutes ?? 0) > 0) SoftBadge(label: l.wtEarlyLeave(workDuration(d.earlyLeaveMinutes, l)), tone: Tone.warn),
              if ((d.overtimeMinutes ?? 0) > 0) SoftBadge(label: l.wtOvertime(workDuration(d.overtimeMinutes, l)), tone: Tone.accent),
            ]),
          ],
          const SizedBox(height: 12),
          Text(l.wtFactNote, style: TextStyle(fontSize: 11.5, color: c.ink3)),
          const SizedBox(height: 4),
          Text(l.wtTimeNote(v?.lateGraceMinutes ?? 0), style: TextStyle(fontSize: 11.5, color: c.ink3)),
        ],
      ),
    );
  }
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(left: 4, bottom: 8),
        child: Text(text, style: TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: context.ob.ink)),
      );
}

class _TotalsGrid extends StatelessWidget {
  const _TotalsGrid(this.t);

  final WorkTotals t;

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final c = context.ob;
    Widget tile(String label, String value, Color color) => ObCard(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(label, maxLines: 1, overflow: TextOverflow.ellipsis, style: TextStyle(fontSize: 11.5, color: c.ink3)),
            const SizedBox(height: 2),
            Text(value, maxLines: 1, overflow: TextOverflow.ellipsis, style: TextStyle(fontSize: 16, fontWeight: FontWeight.w700, color: color)),
          ]),
        );
    final tiles = [
      tile(l.wtPlannedDays, '${t.plannedDays}', c.ink),
      tile(l.wtFullDays, '${t.fullDays}', c.ok),
      tile(l.wtLateCount, '${t.lateCount} · ${workDuration(t.lateMinutes, l)}', t.lateCount > 0 ? c.bad : c.ink),
      tile(l.wtEarlyCount, '${t.earlyLeaveCount} · ${workDuration(t.earlyLeaveMinutes, l)}', t.earlyLeaveCount > 0 ? c.warn : c.ink),
      tile(l.wtWorked, workDuration(t.workedMinutes, l), c.ink),
      tile(l.wtAbsences, '${t.absences}', t.absences > 0 ? c.bad : c.ink),
    ];
    return GridView.count(
      crossAxisCount: 2,
      shrinkWrap: true,
      physics: const NeverScrollableScrollPhysics(),
      mainAxisSpacing: 8,
      crossAxisSpacing: 8,
      childAspectRatio: 2.6,
      children: tiles,
    );
  }
}

class _WeekCard extends StatelessWidget {
  const _WeekCard(this.s);

  final WorkSchedule? s;

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final c = context.ob;
    final names = l.wtWeekdays.split(',');
    return ObCard(
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Text(l.wtWeek, style: TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: c.ink)),
        const SizedBox(height: 4),
        if (s == null)
          Text(l.wtNoSchedule, style: TextStyle(fontSize: 13, color: c.ink2))
        else ...[
          Text(l.wtValidFrom(_dmy(s!.validFrom)) + (s!.note == null ? '' : ' · ${s!.note}'), style: TextStyle(fontSize: 12, color: c.ink3)),
          const SizedBox(height: 8),
          for (var i = 0; i < 7; i++)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 4),
              child: Row(children: [
                SizedBox(width: 36, child: Text(i < names.length ? names[i] : '', style: TextStyle(fontWeight: FontWeight.w600, color: c.ink))),
                Expanded(
                  child: Text(
                    switch (i < s!.days.length ? s!.days[i] : null) {
                      final WorkShift d => '${d.start}–${d.end}${d.breakStart != null && d.breakEnd != null ? ' · ${l.wtBreak('${d.breakStart}–${d.breakEnd}')}' : ''}',
                      null => l.wtDayOff,
                    },
                    style: TextStyle(color: c.ink2, fontFeatures: const [FontFeature.tabularFigures()]),
                  ),
                ),
              ]),
            ),
        ],
      ]),
    );
  }
}

class _LateCard extends StatelessWidget {
  const _LateCard(this.days);

  final List<WorkDayRow> days;

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final c = context.ob;
    final late = days.where((d) => (d.lateMinutes ?? 0) > 0).toList();
    return ObCard(
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Text(l.wtLateHistory, style: TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: c.ink)),
        const SizedBox(height: 6),
        if (late.isEmpty) Text(l.wtNoLate, style: TextStyle(fontSize: 13, color: c.ink2)),
        for (final d in late)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: 5),
            child: Row(children: [
              Expanded(child: Text('${_dmy(d.date)} · ${l.wtShiftFrom(d.planStart ?? '—')}', style: TextStyle(fontSize: 13, color: c.ink))),
              Text('${d.start?.time ?? ''} (+${workDuration(d.lateMinutes, l)})', style: TextStyle(fontSize: 13, fontWeight: FontWeight.w700, color: c.bad)),
            ]),
          ),
      ]),
    );
  }
}

class _WorkedCard extends StatelessWidget {
  const _WorkedCard(this.days);

  final List<WorkDayRow> days;

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final c = context.ob;
    final worked = days.where((d) => d.start != null).toList();
    return ObCard(
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Text(l.wtWorkedDays, style: TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: c.ink)),
        const SizedBox(height: 6),
        if (worked.isEmpty) Text(l.wtNoWorked, style: TextStyle(fontSize: 13, color: c.ink2)),
        for (final d in worked)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: 5),
            child: Row(children: [
              SizedBox(width: 86, child: Text(_dmy(d.date), style: TextStyle(fontSize: 13, color: c.ink))),
              Expanded(child: Text('${d.start?.time ?? ''}–${d.end?.time ?? '…'}', style: TextStyle(fontSize: 13, color: c.ink2))),
              Text(workDuration(d.workedMinutes, l), style: TextStyle(fontSize: 13, fontWeight: FontWeight.w700, color: c.ink)),
              const SizedBox(width: 8),
              SoftBadge(label: workStatusLabel(d.status, l), tone: workStatusTone(d.status)),
            ]),
          ),
      ]),
    );
  }
}

// ───────────── Руководитель ─────────────

class _TeamDay extends ConsumerStatefulWidget {
  const _TeamDay({this.initialDate, this.agent});

  final String? initialDate;
  final String? agent;

  @override
  ConsumerState<_TeamDay> createState() => _TeamDayState();
}

class _TeamDayState extends ConsumerState<_TeamDay> {
  late String _date;

  @override
  void initState() {
    super.initState();
    final today = tashkentToday(ref.read(clockProvider)());
    final d = widget.initialDate;
    _date = d != null && RegExp(r'^\d{4}-\d{2}-\d{2}$').hasMatch(d) && d.compareTo(today) <= 0 ? d : today;
  }

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final c = context.ob;
    final today = tashkentToday(ref.watch(clockProvider)());
    final key = (date: _date, agent: widget.agent);
    final s = ref.watch(workDayProvider(key));
    final t = s.value;

    Widget count(String label, int n, Tone tone) => Padding(
          padding: const EdgeInsets.only(right: 8),
          child: SoftBadge(label: '$label: $n', tone: n > 0 ? tone : Tone.neutral, size: 12),
        );

    return ObPage(
      title: l.wtTeamTitle,
      onRefresh: () async {
        ref.invalidate(workDayProvider(key));
        await ref.read(workDayProvider(key).future).catchError((Object _) => t!);
      },
      slivers: [
        SliverToBoxAdapter(
          child: Row(children: [
            IconButton(
              tooltip: l.wtPrevDay,
              icon: const Icon(LucideIcons.chevronLeft),
              onPressed: () => setState(() => _date = addDays(_date, -1)),
            ),
            Expanded(child: Text(_dmy(_date), textAlign: TextAlign.center, style: TextStyle(fontSize: 16, fontWeight: FontWeight.w700, color: c.ink))),
            IconButton(
              tooltip: l.wtNextDay,
              icon: const Icon(LucideIcons.chevronRight),
              onPressed: _date.compareTo(today) < 0 ? () => setState(() => _date = addDays(_date, 1)) : null,
            ),
          ]),
        ),
        if (t != null)
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.only(bottom: 12),
              child: SingleChildScrollView(
                scrollDirection: Axis.horizontal,
                clipBehavior: Clip.none,
                child: Row(children: [
                  count(l.wtAgents, t.counts.agents, Tone.neutral),
                  count(l.wtNotStarted, t.counts.notStarted, Tone.bad),
                  count(l.wtLateAgents, t.counts.late, Tone.bad),
                  count(l.wtWorking, t.counts.working, Tone.accent),
                  count(l.wtFinished, t.counts.finished, Tone.ok),
                  count(l.wtAbsent, t.counts.absent, Tone.bad),
                ]),
              ),
            ),
          ),
        if (t == null && s.isLoading)
          const SliverToBoxAdapter(child: LoadingView())
        else if (t == null && s.hasError)
          SliverToBoxAdapter(child: ErrorView(failure: AppFailure.from(s.error!), onRetry: () => ref.invalidate(workDayProvider(key))))
        else if (t != null && t.rows.isEmpty)
          SliverToBoxAdapter(child: EmptyView(icon: LucideIcons.alarmClock, title: l.wtNoAgents, compact: true))
        else if (t != null)
          SliverList.separated(
            itemCount: t.rows.length,
            separatorBuilder: (context, i) => const SizedBox(height: 8),
            itemBuilder: (context, i) => _TeamRow(t.rows[i]),
          ),
        const SliverToBoxAdapter(child: SizedBox(height: 24)),
      ],
    );
  }
}

class _TeamRow extends StatelessWidget {
  const _TeamRow(this.d);

  final WorkDayRow d;

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final c = context.ob;
    final late = (d.lateMinutes ?? 0) > 0 || d.status == 'not_started';
    return ObCard(
      padding: const EdgeInsets.all(14),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(d.name, style: TextStyle(fontSize: 14.5, fontWeight: FontWeight.w600, color: c.ink)),
              Text([d.regionName, ?d.supervisor].where((x) => x.isNotEmpty).join(' · '), style: TextStyle(fontSize: 12, color: c.ink3)),
            ]),
          ),
          SoftBadge(label: workStatusLabel(d.status, l), tone: workStatusTone(d.status)),
        ]),
        const SizedBox(height: 8),
        Wrap(spacing: 14, runSpacing: 4, children: [
          Text('${l.wtShift}: ${workPlanText(d, l)}', style: TextStyle(fontSize: 12.5, color: c.ink2)),
          Text('${l.wtFactStart}: ${d.start?.time ?? '—'}', style: TextStyle(fontSize: 12.5, color: c.ink2)),
          Text('${l.wtLate}: ${workLateText(d, l)}', style: TextStyle(fontSize: 12.5, fontWeight: late ? FontWeight.w700 : FontWeight.w400, color: late ? c.bad : c.ink2)),
          Text('${l.wtFactEnd}: ${d.end?.time ?? '—'}', style: TextStyle(fontSize: 12.5, color: c.ink2)),
          if ((d.earlyLeaveMinutes ?? 0) > 0) Text(l.wtEarlyLeave(workDuration(d.earlyLeaveMinutes, l)), style: TextStyle(fontSize: 12.5, color: c.warn)),
        ]),
      ]),
    );
  }
}
