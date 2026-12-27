import 'package:material_ui/material_ui.dart';
import 'package:kite_ui/shadcn.dart';

/// LocalConnect's brand adaptation of the MIT-licensed Kite design system.
abstract final class LocalConnectTheme {
  static const _green = Color(0xFF126B57);

  static final ShadThemeData shadLight = ShadThemeData(
    brightness: Brightness.light,
    colorScheme: const ShadSlateColorScheme.light().copyWith(
      primary: _green,
      primaryForeground: Colors.white,
      ring: _green,
    ),
  );

  static final ShadThemeData shadDark = ShadThemeData(
    brightness: Brightness.dark,
    colorScheme: const ShadSlateColorScheme.dark().copyWith(
      primary: const Color(0xFF55C7A3),
      primaryForeground: const Color(0xFF06251D),
      ring: const Color(0xFF55C7A3),
    ),
  );

  static ThemeData material(Brightness brightness) {
    final scheme = ColorScheme.fromSeed(seedColor: _green, brightness: brightness);
    return ThemeData(
      colorScheme: scheme,
      inputDecorationTheme: const InputDecorationTheme(border: OutlineInputBorder()),
      cardTheme: const CardThemeData(margin: EdgeInsets.symmetric(vertical: 6)),
    );
  }
}
