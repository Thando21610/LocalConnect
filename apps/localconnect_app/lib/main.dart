import 'package:flutter/foundation.dart';
import 'package:flutter/semantics.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'app/localconnect_app.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  // Flutter Web paints to a canvas; publish the accessibility tree for screen readers.
  if (kIsWeb) SemanticsBinding.instance.ensureSemantics();
  runApp(ProviderScope(retry: (_, _) => null, child: const LocalConnectApp()));
}
