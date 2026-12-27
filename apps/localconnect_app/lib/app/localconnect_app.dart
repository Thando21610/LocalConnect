import 'package:material_ui/material_ui.dart';
import 'package:go_router/go_router.dart';
import 'package:kite_ui/shadcn.dart';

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
    return MaterialApp.router(
      title: 'LocalConnect',
      debugShowCheckedModeBanner: false,
      theme: LocalConnectTheme.light,
      darkTheme: LocalConnectTheme.dark,
      themeMode: ThemeMode.system,
      routerConfig: _router,
      builder: (context, child) {
        final brightness = MediaQuery.platformBrightnessOf(context);
        return ShadTheme(
          data: ShadThemeData(
            brightness: brightness,
            colorScheme: brightness == Brightness.dark
                ? const ShadSlateColorScheme.dark()
                : const ShadSlateColorScheme.light(),
          ),
          child: child ?? const SizedBox.shrink(),
        );
      },
    );
  }
}
