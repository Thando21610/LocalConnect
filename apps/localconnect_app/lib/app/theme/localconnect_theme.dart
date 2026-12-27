import 'package:flutter/material.dart';
import 'package:kite_ui/shadcn.dart';

/// LocalConnect's brand adaptation of the MIT-licensed Kite design system.
/// Kite supplies the semantic surfaces and component styling; this layer owns
/// the LocalConnect brand colours so upstream branding is never exposed.
abstract final class LocalConnectTheme {
  static final ShadThemeData light = ShadThemeData(
    brightness: Brightness.light,
    colorScheme: const ShadSlateColorScheme.light().copyWith(
      primary: const Color(0xFF126B57),
      primaryForeground: Colors.white,
      ring: const Color(0xFF126B57),
    ),
  );

  static final ShadThemeData dark = ShadThemeData(
    brightness: Brightness.dark,
    colorScheme: const ShadSlateColorScheme.dark().copyWith(
      primary: const Color(0xFF55C7A3),
      primaryForeground: const Color(0xFF06251D),
      ring: const Color(0xFF55C7A3),
    ),
  );
}
