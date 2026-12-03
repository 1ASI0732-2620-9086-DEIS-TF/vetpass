import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'package:vetpass_mobile/experimentation/application/owner_experiments.dart';
import 'package:vetpass_mobile/experimentation/application/usage_tracker.dart';
import 'package:vetpass_mobile/experimentation/domain/next_dose.dart';
import 'package:vetpass_mobile/shared/i18n/app_strings.dart';
import 'package:vetpass_mobile/shared/infrastructure/api_client.dart';
import 'package:vetpass_mobile/vaccination/domain/vaccination_card.dart';
import 'package:vetpass_mobile/vaccination/presentation/vaccination_card_tab.dart';

const _base = 'https://api.test/api/v1';

http.Response _json(int status, Object body) => http.Response(jsonEncode(body), status,
    headers: {'content-type': 'application/json; charset=utf-8'});

/// API simulada de eventos y experimentos. Sin red, toda petición falla.
class _Api {
  bool online = true;
  int eventStatus = 202;
  String? condition = 'treatment';
  final events = <Map<String, dynamic>>[];

  late final client = MockClient((request) async {
    if (!online) throw http.ClientException('sin red');
    final path = request.url.path.replaceFirst('/api/v1', '');
    if (path == '/events') {
      if (eventStatus == 202) events.add(jsonDecode(request.body) as Map<String, dynamic>);
      return http.Response('', eventStatus);
    }
    if (path == '/experiments/EXP02/assignment') {
      return _json(200, {'experiment': 'EXP02', 'participating': condition != null, 'condition': condition});
    }
    return _json(404, {});
  });

  ApiClient get api => ApiClient(baseUrl: _base, client: client)..token = 't';
}

VaccinationCard _cardWithNextDose(String expectedDate) => VaccinationCard.fromJson({
      'status': 'Pending',
      'nextDose': {
        'id': 'd2', 'vaccineName': 'Quíntuple', 'sequenceNumber': 2, 'isBooster': false,
        'expectedDate': expectedDate, 'applicationDate': null, 'batchCode': null,
        'status': 'Pending', 'isOverdue': false,
      },
      'doses': <Object>[],
    });

void main() {
  setUp(() => SharedPreferences.setMockInitialValues({}));

  group('próxima dosis', () {
    final today = DateTime(2026, 11, 7, 21, 30);

    test('cuenta días de calendario, negativos si ya venció', () {
      expect(daysUntil('2026-11-19', today), 12);
      expect(daysUntil('2026-11-07', today), 0);
      expect(daysUntil('2026-11-04', today), -3);
    });

    test('agrupa los días en los tres plazos de la pregunta', () {
      expect([-3, 0, 7].map(windowOf), everyElement(DoseWindow.thisWeek));
      expect([8, 30].map(windowOf), everyElement(DoseWindow.thisMonth));
      expect(windowOf(31), DoseWindow.later);
    });

    test('la cuenta regresiva se lee en cada idioma', () {
      final es = AppStrings('es');
      final en = AppStrings('en');
      expect([12, 1, 0, -1, -3].map(es.countdown),
          ['en 12 días', 'mañana', 'hoy', 'vencida hace 1 día', 'vencida hace 3 días']);
      expect(en.countdown(12), 'in 12 days');
      expect(en.countdown(-3), 'overdue by 3 days');
    });
  });

  group('cartilla con cuenta regresiva (US20)', () {
    Future<void> show(WidgetTester tester, {required bool countdown, required String date}) =>
        tester.pumpWidget(MaterialApp(
          home: Scaffold(
            body: VaccinationCardTab(
              card: _cardWithNextDose(date),
              texts: AppStrings('es'),
              clinic: null,
              showsCountdown: countdown,
              today: DateTime(2026, 11, 7),
            ),
          ),
        ));

    testWidgets('en la condición experimental dice cuántos días faltan', (tester) async {
      await show(tester, countdown: true, date: '2026-11-19');
      expect(find.textContaining('en 12 días · 19/11/2026'), findsOneWidget);
    });

    testWidgets('una dosis vencida dice hace cuántos días', (tester) async {
      await show(tester, countdown: true, date: '2026-11-04');
      expect(find.textContaining('vencida hace 3 días · 04/11/2026'), findsOneWidget);
    });

    testWidgets('en la condición de control muestra solo la fecha', (tester) async {
      await show(tester, countdown: false, date: '2026-11-19');
      expect(find.textContaining('días'), findsNothing);
      expect(find.textContaining('19/11/2026'), findsOneWidget);
    });
  });

  group('medición del uso (US24)', () {
    test('envía el evento con sus propiedades, sin las vacías', () async {
      final server = _Api();

      await UsageTracker(server.api).track('card_viewed', {'variant': 'control', 'extra': null});

      expect(server.events.single['name'], 'card_viewed');
      expect(server.events.single['properties'], {'variant': 'control'});
      expect(server.events.single['occurredAt'], isNotNull);
    });

    test('sin red guarda los eventos y los envía en orden al volver la conexión', () async {
      final server = _Api()..online = false;
      final tracker = UsageTracker(server.api);

      await tracker.track('app_opened');
      await tracker.track('history_viewed');
      expect(server.events, isEmpty);

      server.online = true;
      await tracker.flush();

      expect(server.events.map((e) => e['name']), ['app_opened', 'history_viewed']);
      await tracker.flush();
      expect(server.events, hasLength(2));
    });

    test('un evento que la API rechaza se descarta en lugar de reintentarse', () async {
      final server = _Api()..eventStatus = 400;
      final tracker = UsageTracker(server.api);

      await tracker.track('app_opened');
      server.eventStatus = 202;
      await tracker.flush();

      expect(server.events, isEmpty);
    });

    test('al cerrar la sesión se descartan los eventos en espera', () async {
      final server = _Api()..online = false;
      final tracker = UsageTracker(server.api);
      await tracker.track('app_opened');

      await tracker.clear();
      server.online = true;
      await tracker.flush();

      expect(server.events, isEmpty);
    });
  });

  group('pregunta de EXP02 (US21)', () {
    test('se hace una sola vez, pasadas 24 horas desde que el dueño entró al experimento', () async {
      final experiments = OwnerExperiments(_Api().api);

      expect(await experiments.nextDoseCondition('c1'), 'treatment');
      expect(await experiments.shouldAskNextDose('c1'), isFalse);

      final preferences = await SharedPreferences.getInstance();
      await preferences.setString('vetpass.exp02.desde.c1',
          DateTime.now().toUtc().subtract(const Duration(hours: 25)).toIso8601String());
      expect(await experiments.shouldAskNextDose('c1'), isTrue);

      await experiments.markAsked('c1');
      expect(await experiments.shouldAskNextDose('c1'), isFalse);
    });

    test('quien no participa no recibe la pregunta', () async {
      final experiments = OwnerExperiments((_Api()..condition = null).api);

      expect(await experiments.nextDoseCondition('c1'), isNull);
      expect(await experiments.shouldAskNextDose('c1'), isFalse);
    });
  });
}
