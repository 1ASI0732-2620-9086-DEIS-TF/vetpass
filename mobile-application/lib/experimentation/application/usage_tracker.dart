import 'dart:convert';
import 'package:shared_preferences/shared_preferences.dart';
import '../../shared/infrastructure/api_client.dart';
import '../infrastructure/experimentation_api.dart';

/// Medición del uso de la aplicación (US24). Los eventos llevan solo su nombre,
/// el momento y las propiedades del plan de seguimiento; la API los asocia al
/// seudónimo del dueño, nunca a su nombre ni a su correo.
///
/// Sin red, los eventos esperan en el teléfono y salen cuando vuelve la
/// conexión, con el momento en que ocurrieron (US24-E2). Medir nunca
/// interrumpe al dueño: ninguna falla de envío llega a la interfaz.
class UsageTracker {
  UsageTracker(ApiClient api) : _api = ExperimentationApi(api);

  static const _key = 'vetpass.eventos';

  /// Tope de eventos en espera: una semana sin red de un uso normal cabe con
  /// holgura, y la API no acepta eventos de más de siete días.
  static const maximumPending = 200;

  final ExperimentationApi _api;
  Future<void>? _sending;

  Future<void> track(String name, [Map<String, Object?> properties = const {}]) async {
    final pending = await _pending();
    pending.add({
      'name': name,
      'properties': {
        for (final entry in properties.entries)
          if (entry.value != null) entry.key: entry.value,
      },
      'occurredAt': DateTime.now().toUtc().toIso8601String(),
    });
    await _save(pending.length > maximumPending
        ? pending.sublist(pending.length - maximumPending)
        : pending);
    await flush();
  }

  /// Envía los eventos en espera, en orden. Si varias llamadas coinciden,
  /// comparten un solo envío.
  Future<void> flush() => _sending ??= _sendPending().whenComplete(() => _sending = null);

  /// Descarta los eventos en espera. Se llama al cerrar la sesión: la API
  /// atribuye cada evento al dueño de la sesión que lo envía, y no deben
  /// salir con la del siguiente.
  Future<void> clear() async {
    final preferences = await SharedPreferences.getInstance();
    await preferences.remove(_key);
  }

  Future<void> _sendPending() async {
    final pending = await _pending();
    while (pending.isNotEmpty) {
      try {
        await _api.record(pending.first);
      } on ApiException catch (failure) {
        // Sin red, o con el servidor caído, se reintenta después. Un rechazo
        // de la API —un evento vencido, por ejemplo— no se resolverá
        // reintentando: el evento se descarta.
        if (failure.noNetwork || failure.status >= 500 || failure.unauthorized) break;
      }
      pending.removeAt(0);
      await _save(pending);
    }
  }

  Future<List<Map<String, dynamic>>> _pending() async {
    final preferences = await SharedPreferences.getInstance();
    final saved = preferences.getString(_key);
    if (saved == null) return [];
    try {
      return (jsonDecode(saved) as List).cast<Map<String, dynamic>>();
    } catch (_) {
      return [];
    }
  }

  Future<void> _save(List<Map<String, dynamic>> pending) async {
    final preferences = await SharedPreferences.getInstance();
    await preferences.setString(_key, jsonEncode(pending));
  }
}
