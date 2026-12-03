import 'package:shared_preferences/shared_preferences.dart';
import '../../shared/infrastructure/api_client.dart';
import '../infrastructure/experimentation_api.dart';

/// Experimentos del capítulo VIII que alcanzan al dueño en la aplicación.
class OwnerExperiments {
  OwnerExperiments(ApiClient api) : _api = ExperimentationApi(api);

  static const nextDoseCountdown = 'EXP02';
  static const control = 'control';
  static const treatment = 'treatment';

  /// Tiempo que debe pasar desde que el dueño entra a EXP02 hasta que se le
  /// pregunta por la próxima dosis (US21-E1): la respuesta debe venir de lo
  /// que recuerda de la cartilla, no de haberla visto hace un momento.
  static const questionDelay = Duration(hours: 24);

  final ExperimentationApi _api;
  Future<String?>? _nextDose;

  /// Condición de EXP02 del dueño, o null si no participa. Ante una falla
  /// también es null: la cartilla se muestra como hoy, que es el control.
  Future<String?> nextDoseCondition(String clientId) =>
      _nextDose ??= _drawNextDose(clientId);

  /// El dueño participa, pasó el plazo y nunca se le preguntó (US21).
  Future<bool> shouldAskNextDose(String clientId) async {
    if (await nextDoseCondition(clientId) == null) return false;

    final preferences = await SharedPreferences.getInstance();
    if (preferences.getBool(_askedKey(clientId)) ?? false) return false;

    final since = DateTime.tryParse(preferences.getString(_sinceKey(clientId)) ?? '');
    return since != null && DateTime.now().toUtc().difference(since) >= questionDelay;
  }

  /// Se pregunta una sola vez, se responda o se omita (US21-E2).
  Future<void> markAsked(String clientId) async {
    final preferences = await SharedPreferences.getInstance();
    await preferences.setBool(_askedKey(clientId), true);
  }

  /// Olvida la condición en memoria, al cerrar la sesión.
  void reset() => _nextDose = null;

  Future<String?> _drawNextDose(String clientId) async {
    try {
      final condition = await _api.conditionOf(nextDoseCountdown);
      if (condition != null) {
        final preferences = await SharedPreferences.getInstance();
        if (!preferences.containsKey(_sinceKey(clientId))) {
          await preferences.setString(_sinceKey(clientId), DateTime.now().toUtc().toIso8601String());
        }
      }
      return condition;
    } on ApiException {
      _nextDose = null;
      return null;
    }
  }

  static String _askedKey(String clientId) => 'vetpass.exp02.preguntado.$clientId';
  static String _sinceKey(String clientId) => 'vetpass.exp02.desde.$clientId';
}
