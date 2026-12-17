import 'dart:math' as math;

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_providers.dart';
import '../../../core/auth/perm.dart';
import '../../../core/auth/user_profile.dart';
import '../../../core/core_providers.dart';
import '../../../l10n/gen/app_localizations.dart';
import '../../dashboard/domain/home_view.dart';
import '../data/worktime_models.dart';

/// Торговый представитель (охват «Продаж» уровня «ТП»): у него «Мой рабочий график» (начало и окончание дня — по визитам Linko).
bool isSalesAgent(UserProfile? p) => p != null && p.can(Perm.salesRead) && p.salesScope?.level == 'Agent';

/// Сегодня по Ташкенту, yyyy-mm-dd — как «сегодня» сервера.
String tashkentToday(DateTime now) => isoDate(tashkentNow(now));

/// «Мой рабочий график» за текущий месяц по сегодня.
final myWorkTimeProvider = FutureProvider.autoDispose<WorkAgentView>((ref) {
  final today = tashkentToday(ref.read(clockProvider)());
  return ref.read(apiClientProvider).get('/api/sales/worktime/me', WorkAgentView.fromJson, query: {'from': '${today.substring(0, 8)}01', 'to': today});
});

/// День руководителя: ТП его охвата (решает сервер); agent — один ТП (ссылка из уведомления).
final workDayProvider = FutureProvider.autoDispose.family<WorkDayTable, ({String date, String? agent})>((ref, q) {
  return ref.read(apiClientProvider).get('/api/sales/worktime/day', WorkDayTable.fromJson, query: {'date': q.date, 'agent': q.agent});
});

// ───────────── Подписи ─────────────

/// «45 мин», «2 ч», «1 ч 05 мин», «—».
String workDuration(int? minutes, AppLocalizations l) {
  if (minutes == null) return '—';
  final m = math.max(0, minutes);
  final h = m ~/ 60;
  final r = m % 60;
  if (h == 0) return l.wtMin(r);
  return r == 0 ? l.wtHours('$h') : l.wtHoursMin('$h', r.toString().padLeft(2, '0'));
}

/// План дня: «09:00–18:00», праздник, разовый выходной, выходной, нет графика.
String workPlanText(WorkDayRow d, AppLocalizations l) {
  if (d.planStart != null && d.planEnd != null) return '${d.planStart}–${d.planEnd}';
  return switch (d.planBasis) {
    'holiday' => l.wtHoliday(d.holidayName ?? ''),
    'override' => l.wtDayOffOnce,
    'schedule' => l.wtDayOff,
    _ => l.wtStNoSchedule,
  };
}

/// Опоздание: минуты; ещё не начал после начала смены — «уже …».
String workLateText(WorkDayRow d, AppLocalizations l) {
  if (d.status == 'not_started' && d.lateNowMinutes != null) return l.wtLateNow(workDuration(d.lateNowMinutes, l));
  return (d.lateMinutes ?? 0) > 0 ? workDuration(d.lateMinutes, l) : '—';
}

String workStatusLabel(String status, AppLocalizations l) => switch (status) {
      'no_schedule' => l.wtStNoSchedule,
      'day_off' => l.wtStDayOff,
      'day_off_work' => l.wtStDayOffWork,
      'future' => l.wtStFuture,
      'upcoming' => l.wtStUpcoming,
      'not_started' => l.wtStNotStarted,
      'waiting_data' => l.wtStWaiting,
      'working' => l.wtStWorking,
      'finished' => l.wtStFinished,
      'no_end' => l.wtStNoEnd,
      'absent' => l.wtStAbsent,
      _ => status,
    };

String workSourceLabel(String source, AppLocalizations l) => switch (source) {
      'correction' => l.wtSrcCorrection,
      _ => l.wtSrcLinko,
    };
