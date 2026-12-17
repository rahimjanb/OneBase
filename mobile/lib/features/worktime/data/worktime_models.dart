// «Рабочее время» ТП: ответы `/api/sales/worktime/*` (как lib/sales/worktime.ts веба). Все расчёты — на сервере
// (SalesWorkTimeService / WorkTimeMath): приложение только показывает. Кнопок нет — начало и окончание дня берутся из визитов Linko.

int? _int(Object? v) => v is num ? v.toInt() : null;
String? _str(Object? v) => v is String ? v : null;
Map<String, Object?> _map(Object? v) => v is Map ? v.cast<String, Object?>() : const {};
List<Object?> _list(Object? v) => v is List ? v : const [];

/// Отметка факта: время «ЧЧ:ММ» по Ташкенту и источник — linko (первый / последний визит) или correction (исправление руководителя).
class WorkMark {
  const WorkMark({required this.time, required this.source});

  final String time;
  final String source;

  static WorkMark? fromJson(Object? json) {
    final m = _map(json);
    final time = _str(m['time']);
    if (time == null) return null;
    return WorkMark(time: time, source: _str(m['source']) ?? 'linko');
  }
}

/// Строка дня ТП: план, факт, итог расчёта сервера и статус (коды WorkDayStatus).
class WorkDayRow {
  const WorkDayRow({
    required this.agentId,
    required this.name,
    required this.regionName,
    this.supervisor,
    required this.date,
    required this.planBasis,
    this.planTitle,
    this.planStart,
    this.planEnd,
    this.start,
    this.end,
    this.lastLinkoMark,
    required this.status,
    this.lateMinutes,
    this.earlyLeaveMinutes,
    this.overtimeMinutes,
    this.workedMinutes,
    this.lateNowMinutes,
    this.remainingMinutes,
  });

  final int agentId;
  final String name;
  final String regionName;
  final String? supervisor;
  final String date;
  final String planBasis;
  final String? planTitle;
  final String? planStart;
  final String? planEnd;
  final WorkMark? start;
  final WorkMark? end;
  final String? lastLinkoMark;
  final String status;
  final int? lateMinutes;
  final int? earlyLeaveMinutes;
  final int? overtimeMinutes;
  final int? workedMinutes;
  final int? lateNowMinutes;
  final int? remainingMinutes;

  factory WorkDayRow.fromJson(Object? json) {
    final m = _map(json);
    return WorkDayRow(
      agentId: _int(m['agentId']) ?? 0,
      name: _str(m['name']) ?? '',
      regionName: _str(m['regionName']) ?? '',
      supervisor: _str(m['supervisor']),
      date: _str(m['date']) ?? '',
      planBasis: _str(m['planBasis']) ?? 'none',
      planTitle: _str(m['planTitle']),
      planStart: _str(m['planStart']),
      planEnd: _str(m['planEnd']),
      start: WorkMark.fromJson(m['start']),
      end: WorkMark.fromJson(m['end']),
      lastLinkoMark: _str(m['lastLinkoMark']),
      status: _str(m['status']) ?? 'no_schedule',
      lateMinutes: _int(m['lateMinutes']),
      earlyLeaveMinutes: _int(m['earlyLeaveMinutes']),
      overtimeMinutes: _int(m['overtimeMinutes']),
      workedMinutes: _int(m['workedMinutes']),
      lateNowMinutes: _int(m['lateNowMinutes']),
      remainingMinutes: _int(m['remainingMinutes']),
    );
  }

  /// Перерыв из подписи плана сервера («09:00–18:00, перерыв 13:00–14:00») — «13:00–14:00» или null.
  String? get breakTime => planTitle == null ? null : RegExp(r'перерыв (\d{2}:\d{2}–\d{2}:\d{2})').firstMatch(planTitle!)?.group(1);

  /// Название праздника из подписи сервера «Праздник: …».
  String? get holidayName {
    if (planBasis != 'holiday' || planTitle == null) return null;
    final i = planTitle!.indexOf(':');
    return i < 0 ? planTitle : planTitle!.substring(i + 1).trim();
  }
}

/// Смена дня недели в графике.
class WorkShift {
  const WorkShift({required this.start, required this.end, this.breakStart, this.breakEnd});

  final String start;
  final String end;
  final String? breakStart;
  final String? breakEnd;

  static WorkShift? fromJson(Object? json) {
    final m = _map(json);
    final start = _str(m['start']);
    final end = _str(m['end']);
    if (start == null || end == null) return null;
    return WorkShift(start: start, end: end, breakStart: _str(m['breakStart']), breakEnd: _str(m['breakEnd']));
  }
}

/// Действующая версия графика: 7 дней пн…вс (null — выходной).
class WorkSchedule {
  const WorkSchedule({required this.validFrom, required this.days, this.note});

  final String validFrom;
  final List<WorkShift?> days;
  final String? note;

  static WorkSchedule? fromJson(Object? json) {
    if (json is! Map) return null;
    final m = _map(json);
    return WorkSchedule(
      validFrom: _str(m['validFrom']) ?? '',
      days: [for (final d in _list(m['days'])) WorkShift.fromJson(d)],
      note: _str(m['note']),
    );
  }
}

/// Итоги периода (строка отчёта сервера).
class WorkTotals {
  const WorkTotals({
    this.plannedDays = 0,
    this.fullDays = 0,
    this.lateCount = 0,
    this.lateMinutes = 0,
    this.earlyLeaveCount = 0,
    this.earlyLeaveMinutes = 0,
    this.workedMinutes = 0,
    this.absences = 0,
  });

  final int plannedDays;
  final int fullDays;
  final int lateCount;
  final int lateMinutes;
  final int earlyLeaveCount;
  final int earlyLeaveMinutes;
  final int workedMinutes;
  final int absences;

  factory WorkTotals.fromJson(Object? json) {
    final m = _map(json);
    return WorkTotals(
      plannedDays: _int(m['plannedDays']) ?? 0,
      fullDays: _int(m['fullDays']) ?? 0,
      lateCount: _int(m['lateCount']) ?? 0,
      lateMinutes: _int(m['lateMinutes']) ?? 0,
      earlyLeaveCount: _int(m['earlyLeaveCount']) ?? 0,
      earlyLeaveMinutes: _int(m['earlyLeaveMinutes']) ?? 0,
      workedMinutes: _int(m['workedMinutes']) ?? 0,
      absences: _int(m['absences']) ?? 0,
    );
  }
}

/// «Мой рабочий график»: сегодня, график, дни периода, итоги.
class WorkAgentView {
  const WorkAgentView({
    required this.agentName,
    this.current,
    required this.today,
    required this.days,
    required this.totals,
    required this.isMe,
    required this.lateGraceMinutes,
  });

  final String agentName;
  final WorkSchedule? current;
  final WorkDayRow today;
  final List<WorkDayRow> days;
  final WorkTotals totals;
  final bool isMe;
  final int lateGraceMinutes;

  factory WorkAgentView.fromJson(Object? json) {
    final m = _map(json);
    return WorkAgentView(
      agentName: _str(_map(m['agent'])['name']) ?? '',
      current: WorkSchedule.fromJson(m['current']),
      today: WorkDayRow.fromJson(m['today']),
      days: [for (final d in _list(m['days'])) WorkDayRow.fromJson(d)],
      totals: WorkTotals.fromJson(m['totals']),
      isMe: m['isMe'] == true,
      lateGraceMinutes: _int(_map(m['settings'])['lateGraceMinutes']) ?? 0,
    );
  }
}

/// Счётчики дня руководителя.
class WorkDayCounts {
  const WorkDayCounts({this.agents = 0, this.working = 0, this.finished = 0, this.notStarted = 0, this.late = 0, this.earlyLeave = 0, this.absent = 0});

  final int agents;
  final int working;
  final int finished;
  final int notStarted;
  final int late;
  final int earlyLeave;
  final int absent;

  factory WorkDayCounts.fromJson(Object? json) {
    final m = _map(json);
    return WorkDayCounts(
      agents: _int(m['agents']) ?? 0,
      working: _int(m['working']) ?? 0,
      finished: _int(m['finished']) ?? 0,
      notStarted: _int(m['notStarted']) ?? 0,
      late: _int(m['late']) ?? 0,
      earlyLeave: _int(m['earlyLeave']) ?? 0,
      absent: _int(m['absent']) ?? 0,
    );
  }
}

/// Таблица дня руководителя (ТП его охвата — решает сервер).
class WorkDayTable {
  const WorkDayTable({required this.date, required this.rows, required this.counts});

  final String date;
  final List<WorkDayRow> rows;
  final WorkDayCounts counts;

  factory WorkDayTable.fromJson(Object? json) {
    final m = _map(json);
    return WorkDayTable(
      date: _str(m['date']) ?? '',
      rows: [for (final r in _list(m['rows'])) WorkDayRow.fromJson(r)],
      counts: WorkDayCounts.fromJson(m['counts']),
    );
  }
}
