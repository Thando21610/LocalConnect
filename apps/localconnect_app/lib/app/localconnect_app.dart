import 'package:flutter/material.dart' as flutter;
import 'package:material_ui/material_ui.dart';
import 'package:kite_ui/shadcn.dart' as shad;
import 'package:go_router/go_router.dart';

import '../features/discovery/presentation/home_page.dart';
import 'theme/localconnect_theme.dart';

final _router = GoRouter(
  routes: [
    GoRoute(path: '/', builder: (context, state) => const HomePage()),
  ],
);

class LocalConnectApp extends StatelessWidget {
  const LocalConnectApp({super.key});

  @override
  Widget build(BuildContext context) {
    return shad.ShadApp.router(
      title: 'LocalConnect',
      themeMode: flutter.ThemeMode.system,
      theme: LocalConnectTheme.light,
      darkTheme: LocalConnectTheme.dark,
      routerConfig: _router,
    );
  }
}
