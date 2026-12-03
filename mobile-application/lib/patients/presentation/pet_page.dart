import 'dart:async';
import 'package:flutter/material.dart';
import '../../experimentation/application/owner_experiments.dart';
import '../../experimentation/domain/next_dose.dart';
import '../../iam/application/session.dart';
import '../../medical_records/domain/visit.dart';
import '../../medical_records/infrastructure/medical_records_api.dart';
import '../../medical_records/presentation/record_tab.dart';
import '../../shared/i18n/app_strings.dart';
import '../../shared/presentation/theme.dart';
import '../../vaccination/domain/vaccination_card.dart';
import '../../vaccination/infrastructure/vaccination_api.dart';
import '../../vaccination/presentation/vaccination_card_tab.dart';
import '../domain/pet.dart';

/// Ficha de una mascota. Cartilla e historial son pestañas de la misma
/// pantalla y no pantallas encadenadas, de modo que la profundidad de
/// navegación no pase de tres niveles (sección 4.2.5).
///
/// Mide qué consulta el dueño —la cartilla o el historial— (US24) y, si
/// participa en EXP02, al cerrar la ficha le pregunta una vez cuándo toca la
/// próxima dosis (US21).
class PetPage extends StatefulWidget {
  const PetPage({
    super.key,
    required this.session,
    required this.language,
    required this.pet,
  });

  final Session session;
  final LanguageController language;
  final Pet pet;

  @override
  State<PetPage> createState() => _PetPageState();
}

class _PetPageState extends State<PetPage> with SingleTickerProviderStateMixin {
  late final TabController _tabs = TabController(length: 2, vsync: this);
  late Future<(VaccinationCard, List<Visit>)> _details;

  /// Condición de EXP02, o null si el dueño no participa.
  String? _condition;
  VaccinationCard? _card;
  bool _asksOnClose = false;

  String? get _clientId => widget.session.user?.clientId;

  @override
  void initState() {
    super.initState();
    _details = _load();
    _tabs.addListener(() {
      if (_tabs.indexIsChanging || _card == null) return;
      _track(_tabs.index == 0 ? 'card_viewed' : 'history_viewed');
    });
  }

  @override
  void dispose() {
    _tabs.dispose();
    super.dispose();
  }

  Future<(VaccinationCard, List<Visit>)> _load() async {
    final card = VaccinationApi(widget.session.api).cardOf(widget.pet.id);
    final history = MedicalRecordsApi(widget.session.api).historyOf(widget.pet.id);
    final clientId = _clientId;
    final condition = clientId == null
        ? Future<String?>.value()
        : widget.session.experiments.nextDoseCondition(clientId);

    final details = (await card, await history);
    _card = details.$1;
    _condition = await condition;
    _asksOnClose = clientId != null &&
        _card!.nextDose != null &&
        await widget.session.experiments.shouldAskNextDose(clientId);

    // La ficha abre en la pestaña de la cartilla.
    _track('card_viewed');
    if (mounted) setState(() {});
    return details;
  }

  void _track(String name) {
    final variant = name == 'card_viewed' ? _condition : null;
    unawaited(widget.session.usage.track(name, {'variant': variant}));
  }

  /// Pregunta de EXP02 (US21): una sola vez, se responda o se omita.
  Future<void> _askNextDose() async {
    final clientId = _clientId!;
    final next = _card!.nextDose!;
    final texts = widget.language.texts;
    final expected = windowOf(daysUntil(next.expectedDate, DateTime.now()));

    final answer = await showModalBottomSheet<DoseWindow>(
      context: context,
      builder: (context) => _NextDoseQuestion(texts: texts, pet: widget.pet.name),
    );

    await widget.session.experiments.markAsked(clientId);
    if (answer != null) {
      unawaited(widget.session.usage.track('next_dose_answered',
          {'variant': _condition, 'correct': answer == expected}));
    }
  }

  @override
  Widget build(BuildContext context) {
    final texts = widget.language.texts;
    final clinic = widget.session.user?.clinicName;

    return PopScope(
      canPop: !_asksOnClose,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        setState(() => _asksOnClose = false);
        await _askNextDose();
        if (context.mounted) Navigator.of(context).pop();
      },
      child: Scaffold(
        appBar: AppBar(
          title: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(widget.pet.name),
              Text(
                '${texts.species(widget.pet.species)} · ${texts.age(widget.pet.ageInWeeks)}',
                style: Theme.of(context)
                    .textTheme
                    .labelSmall
                    ?.copyWith(color: VetPassColors.neutral600),
              ),
            ],
          ),
          bottom: TabBar(
            controller: _tabs,
            labelColor: VetPassColors.primary,
            unselectedLabelColor: VetPassColors.neutral600,
            indicatorColor: VetPassColors.primary,
            tabs: [Tab(text: texts.card), Tab(text: texts.history)],
          ),
        ),
        body: FutureBuilder<(VaccinationCard, List<Visit>)>(
          future: _details,
          builder: (context, snapshot) {
            if (snapshot.connectionState == ConnectionState.waiting) {
              return const Center(child: CircularProgressIndicator());
            }
            if (snapshot.hasError) {
              return Center(
                child: Padding(
                  padding: const EdgeInsets.all(32),
                  child: Text(texts.offline, textAlign: TextAlign.center),
                ),
              );
            }

            final (card, history) = snapshot.data!;
            return TabBarView(
              controller: _tabs,
              children: [
                VaccinationCardTab(
                  card: card,
                  texts: texts,
                  clinic: clinic,
                  showsCountdown: _condition == OwnerExperiments.treatment,
                ),
                RecordTab(
                  visits: history,
                  texts: texts,
                  clinic: clinic,
                  petName: widget.pet.name,
                ),
              ],
            );
          },
        ),
      ),
    );
  }
}

class _NextDoseQuestion extends StatelessWidget {
  const _NextDoseQuestion({required this.texts, required this.pet});

  final AppStrings texts;
  final String pet;

  @override
  Widget build(BuildContext context) {
    final options = {
      DoseWindow.thisWeek: texts.thisWeek,
      DoseWindow.thisMonth: texts.thisMonth,
      DoseWindow.later: texts.later,
    };

    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(24, 24, 24, 16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(texts.nextDoseQuestion(pet), style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 4),
            Text(texts.nextDoseQuestionNote,
                style: Theme.of(context)
                    .textTheme
                    .bodySmall
                    ?.copyWith(color: VetPassColors.neutral600)),
            const SizedBox(height: 16),
            for (final option in options.entries) ...[
              OutlinedButton(
                onPressed: () => Navigator.of(context).pop(option.key),
                child: Text(option.value),
              ),
              const SizedBox(height: 8),
            ],
            TextButton(
              onPressed: () => Navigator.of(context).pop(),
              child: Text(texts.skip),
            ),
          ],
        ),
      ),
    );
  }
}
