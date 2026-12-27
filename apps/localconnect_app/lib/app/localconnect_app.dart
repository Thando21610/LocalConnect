import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:kite_ui/shadcn.dart' as shad;
import 'package:material_ui/material_ui.dart';

import 'router.dart';
import 'theme/localconnect_theme.dart';

class LocalConnectApp extends ConsumerWidget {
  const LocalConnectApp({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final router = ref.watch(routerProvider);
    // Kite's widgets need a Shad theme; screens use material_ui. ShadApp.custom provides the
    // former while MaterialApp keeps its own localizations.
    return shad.ShadApp.custom(
      theme: LocalConnectTheme.shadLight,
      darkTheme: LocalConnectTheme.shadDark,
      appBuilder: (context) => MaterialApp.router(
        title: 'LocalConnect',
        debugShowCheckedModeBanner: false,
        theme: LocalConnectTheme.material(Brightness.light),
        darkTheme: LocalConnectTheme.material(Brightness.dark),
        routerConfig: router,
        builder: (context, child) => shad.ShadAppBuilder(child: child),
      ),
    );
  }
}
