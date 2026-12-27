import 'package:flutter_test/flutter_test.dart';
import 'package:localconnect_app/app/localconnect_app.dart';

void main() {
  testWidgets('shows LocalConnect discovery home', (tester) async {
    await tester.pumpWidget(const LocalConnectApp());
    expect(find.text('LocalConnect'), findsOneWidget);
    expect(find.text('Discover what’s local.'), findsOneWidget);
    expect(find.text('Explore categories'), findsOneWidget);
  });
}