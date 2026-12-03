import 'dart:async';
import 'package:flutter/material.dart';
import '../../iam/application/session.dart';
import '../../iam/presentation/profile_page.dart';
import '../../patients/presentation/my_pets_page.dart';
import '../i18n/app_strings.dart';

/// Navegación inferior con dos destinos, conforme a la sección 4.2.5:
/// Mis mascotas y Perfil.
///
/// Es la pantalla que abre la aplicación con sesión, de modo que aquí se
/// registra `app_opened` (US24): al abrirla, y al volver a ella tras media hora
/// en segundo plano, que es cuando el dueño la «abre» de nuevo aunque el
/// sistema la haya mantenido viva.
class HomeShell extends StatefulWidget {
  const HomeShell({super.key, required this.session, required this.language});

  final Session session;
  final LanguageController language;

  @override
  State<HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends State<HomeShell> with WidgetsBindingObserver {
  static const _newOpening = Duration(minutes: 30);

  int _destination = 0;
  DateTime? _leftAt;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    unawaited(widget.session.usage.track('app_opened'));
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.paused) {
      _leftAt = DateTime.now();
    } else if (state == AppLifecycleState.resumed) {
      final away = _leftAt == null ? Duration.zero : DateTime.now().difference(_leftAt!);
      // De vuelta en primer plano también salen los eventos que esperaban red.
      unawaited(away >= _newOpening
          ? widget.session.usage.track('app_opened')
          : widget.session.usage.flush());
    }
  }

  @override
  Widget build(BuildContext context) {
    final texts = widget.language.texts;

    return Scaffold(
      body: IndexedStack(
        index: _destination,
        children: [
          MyPetsPage(session: widget.session, language: widget.language),
          ProfilePage(session: widget.session, language: widget.language),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _destination,
        onDestinationSelected: (index) => setState(() => _destination = index),
        destinations: [
          NavigationDestination(
            icon: const Icon(Icons.pets_outlined),
            selectedIcon: const Icon(Icons.pets),
            label: texts.myPets,
          ),
          NavigationDestination(
            icon: const Icon(Icons.person_outline),
            selectedIcon: const Icon(Icons.person),
            label: texts.profile,
          ),
        ],
      ),
    );
  }
}
