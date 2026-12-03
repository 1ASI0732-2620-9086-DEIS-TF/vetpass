import '../../shared/infrastructure/api_client.dart';

class ExperimentationApi {
  ExperimentationApi(this._api);

  final ApiClient _api;

  /// Un evento del plan de seguimiento (TS05, sección 8.2.8).
  Future<void> record(Map<String, dynamic> event) => _api.post('/events', event);

  /// Condición del dueño en un experimento, o null si no participa (TS06).
  Future<String?> conditionOf(String experiment) async {
    final assignment =
        await _api.post('/experiments/$experiment/assignment', {}) as Map<String, dynamic>;
    return assignment['participating'] == true ? assignment['condition'] as String? : null;
  }
}
