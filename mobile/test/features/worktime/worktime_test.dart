import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:onebase_mobile/app/theme/theme.dart';
import 'package:onebase_mobile/core/api/api_client.dart';
import 'package:onebase_mobile/core/api/api_providers.dart';
import 'package:onebase_mobile/core/auth/auth_controller.dart';
import 'package:onebase_mobile/core/auth/user_profile.dart';
import 'package:onebase_mobile/core/core_providers.dart';
import 'package:onebase_mobile/core/navigation/web_links.dart';
import 'package:onebase_mobile/core/network/connectivity.dart';
import 'package:onebase_mobile/features/worktime/data/worktime_models.dart';
import 'package:onebase_mobile/features/worktime/presentation/worktime_providers.dart';
import 'package:onebase_mobile/features/worktime/presentation/worktime_screen.dart';
import 'package:onebase_mobile/l10n/gen/app_localizations.dart';
import 'package:onebase_mobile/l10n/gen/app_localizations_ru.dart';
import 'package:onebase_mobile/l10n/gen/app_localizations_uz.dart';

import '../../helpers/fake_server.dart';
import '../../helpers/test_db.dart';

/// Ответ `/api/sales/worktime/me` — синтетический (не данные компании): смена 09:00–18:00; started — первый визит Linko сегодня в 08:58.
Map<String, Object?> meJson({bool started = false}) => {
      'agent': {'id': 51, 'name': 'Тестовый ТП', 'regionName': 'Регион 1'},
      'current': {
        'id': 's1',
        'validFrom': '2026-12-01',
        'cleared': false,
        'days': [
          for (var i = 0; i < 7; i++) i < 5 ? {'start': '09:00', 'end': '18:00', 'breakStart': '13:00', 'breakEnd': '14:00'} : null,
        ],
        'title': 'Пн–Пт 09:00–18:00',
        'note': null,
      },
      'today': {
        'agentId': 51,
        'name': 'Тестовый ТП',
        'regionName': 'Регион 1',
        'date': '2026-12-17',
        'planBasis': 'schedule',
        'planTitle': '09:00–18:00, перерыв 13:00–14:00',
        'planStart': '09:00',
        'planEnd': '18:00',
        'start': started ? {'time': '08:58', 'source': 'linko'} : null,
        'end': null,
        'lastLinkoMark': started ? '09:40' : null,
        'status': started ? 'working' : 'upcoming',
        'lateMinutes': started ? 0 : null,
        'remainingMinutes': 540,
      },
      'days': [
        {
          'agentId': 51,
          'name': 'Тестовый ТП',
          'regionName': 'Регион 1',
          'date': '2026-12-16',
          'planBasis': 'schedule',
          'planTitle': '09:00–18:00',
          'planStart': '09:00',
          'planEnd': '18:00',
          'start': {'time': '09:20', 'source': 'linko'},
          'end': {'time': '17:30', 'source': 'correction'},
          'status': 'finished',
          'lateMinutes': 20,
          'earlyLeaveMinutes': 30,
          'workedMinutes': 430,
        },
      ],
      'totals': {'plannedDays': 12, 'fullDays': 9, 'lateCount': 1, 'lateMinutes': 20, 'earlyLeaveCount': 1, 'earlyLeaveMinutes': 30, 'workedMinutes': 4300, 'absences': 2},
      'isMe': true,
      'settings': {'lateGraceMinutes': 5},
    };

const agentProfile = UserProfile(id: 'u-1', login: 'tp', name: 'ТП', permissions: ['sales.read'], salesScope: SalesScope(level: 'Agent', home: '/sales/agents/51'));

void main() {
  final ru = AppLocalizationsRu();
  final uz = AppLocalizationsUz();

  test('ответ сервера: сегодня, график, дни, итоги, источники факта', () {
    final v = WorkAgentView.fromJson(meJson());
    expect(v.agentName, 'Тестовый ТП');
    expect(v.current!.days.where((d) => d != null), hasLength(5));
    expect(v.current!.days[5], isNull);
    expect(v.today.status, 'upcoming');
    expect(v.today.breakTime, '13:00–14:00');
    expect([v.days.single.start!.source, v.days.single.end!.source], ['linko', 'correction']);
    expect([v.totals.plannedDays, v.totals.fullDays, v.totals.absences, v.lateGraceMinutes], [12, 9, 2, 5]);
    expect(v.isMe, isTrue);
    final holiday = WorkDayRow.fromJson({'planBasis': 'holiday', 'planTitle': 'Праздник: Новый год', 'status': 'day_off', 'date': '2027-01-01'});
    expect(holiday.holidayName, 'Новый год');
    expect(workPlanText(holiday, uz), 'Bayram: Новый год');
  });

  test('подписи: длительность, опоздание «уже …», план дня, статусы и источники на двух языках', () {
    expect([workDuration(null, ru), workDuration(45, ru), workDuration(120, ru), workDuration(125, ru)], ['—', '45 мин', '2 ч', '2 ч 05 мин']);
    expect(workDuration(125, uz), '2 soat 05 daq.');
    final notStarted = WorkDayRow.fromJson({'status': 'not_started', 'lateNowMinutes': 65, 'planBasis': 'schedule', 'planStart': '09:00', 'planEnd': '18:00'});
    expect(workLateText(notStarted, ru), 'уже 1 ч 05 мин');
    expect(workPlanText(notStarted, ru), '09:00–18:00');
    expect(workPlanText(WorkDayRow.fromJson({'planBasis': 'override', 'status': 'day_off'}), ru), 'Выходной (разово)');
    expect(workPlanText(WorkDayRow.fromJson({'planBasis': 'none', 'status': 'no_schedule'}), ru), 'Нет графика');
    for (final s in ['no_schedule', 'day_off', 'day_off_work', 'future', 'upcoming', 'not_started', 'waiting_data', 'working', 'finished', 'no_end', 'absent']) {
      expect(workStatusLabel(s, ru), isNot(s), reason: s);
      expect(workStatusLabel(s, uz), isNot(s), reason: s);
    }
    expect([workSourceLabel('linko', ru), workSourceLabel('correction', ru)], ['визит Linko', 'исправление']);
    expect([workSourceLabel('linko', uz), workSourceLabel('correction', uz)], ['Linko tashrifi', 'tuzatish']);
    expect(ru.wtWeekdays.split(','), hasLength(7));
    expect(uz.wtWeekdays.split(','), hasLength(7));
  });

  test('ТП — только охват «ТП» с правом продаж; ссылки уведомлений ведут на экран рабочего времени', () {
    expect(isSalesAgent(agentProfile), isTrue);
    expect(isSalesAgent(const UserProfile(id: 'u', login: 'u', name: 'u', permissions: ['sales.read'])), isFalse);
    expect(isSalesAgent(const UserProfile(id: 'u', login: 'u', name: 'u', salesScope: SalesScope(level: 'Agent'))), isFalse);
    expect(appRouteForWeb('/sales/worktime?date=2026-12-17&agent=51'), '/home/worktime?date=2026-12-17&agent=51');
    expect(appRouteForWeb('/sales/worktime'), '/home/worktime');
  });

  testWidgets('экран ТП: смена, начало дня — первый визит Linko, кнопок нет', (tester) async {
    final db = memoryDb();
    addTearDown(db.close);
    final server = FakeServer()..json('GET', '/api/sales/worktime/me', meJson(started: true));
    final dio = Dio(BaseOptions(baseUrl: 'http://onebase.test'))..httpClientAdapter = server.adapter;
    await tester.pumpWidget(ProviderScope(
      retry: (_, _) => null,
      overrides: [
        apiClientProvider.overrideWithValue(ApiClient(dio, parseInBackground: false)),
        appDatabaseProvider.overrideWithValue(db),
        currentProfileProvider.overrideWithValue(agentProfile),
        isOnlineProvider.overrideWith((ref) => Stream.value(true)),
        clockProvider.overrideWithValue(() => DateTime.utc(2026, 12, 17, 3, 0)),
      ],
      child: MaterialApp(
        theme: ObTheme.light(),
        locale: const Locale('ru'),
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        home: const WorkTimeScreen(),
      ),
    ));
    await tester.pumpAndSettle();
    expect(find.text('Мой рабочий график'), findsWidgets);
    expect(find.textContaining('Смена: 09:00–18:00 · перерыв 13:00–14:00'), findsOneWidget);
    expect(find.text('Работает'), findsOneWidget);
    expect(find.text('08:58'), findsOneWidget);
    expect(find.text('визит Linko'), findsOneWidget);
    expect(find.text('последний визит 09:40'), findsOneWidget); // окончания ещё нет — смена идёт
    expect(find.text(AppLocalizationsRu().wtFactNote), findsOneWidget);
    expect(server.requests.first.queryParameters, {'from': '2026-12-01', 'to': '2026-12-17'});
    expect(server.requests.where((r) => r.method == 'POST'), isEmpty);
    expect(find.byType(FilledButton), findsNothing);
    expect(find.byType(OutlinedButton), findsNothing);
    await tester.scrollUntilVisible(find.text('История опозданий'), 300, scrollable: find.byType(Scrollable).first);
    expect(find.text('История опозданий'), findsOneWidget);
  });
}
