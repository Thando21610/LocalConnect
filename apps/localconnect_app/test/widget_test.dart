import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:localconnect_app/app/localconnect_app.dart';
import 'package:localconnect_app/core/network/api_providers.dart';

void main() {
  testWidgets('shows LocalConnect discovery home', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          apiHealthProvider.overrideWith((ref) async => true),
        ],
        child: const LocalConnectApp(),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('LocalConnect'), findsOneWidget);
    expect(find.text('Discover what’s local.'), findsOneWidget);
    expect(find.text('Explore categories'), findsOneWidget);
  });
}
