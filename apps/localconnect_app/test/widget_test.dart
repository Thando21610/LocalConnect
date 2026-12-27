import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:localconnect_app/app/localconnect_app.dart';
import 'package:localconnect_app/core/network/api_providers.dart';
import 'package:localconnect_app/core/storage/secure_token_store.dart';
import 'package:material_ui/material_ui.dart';

/// Test-only stand-in for the network. Each entry is "METHOD /path" to (status, body).
class FakeApi implements HttpClientAdapter {
  FakeApi(this.routes);

  final Map<String, (int, Object?)> routes;
  final requests = <RequestOptions>[];

  @override
  Future<ResponseBody> fetch(RequestOptions options, Stream<Uint8List>? requestStream, Future<void>? cancelFuture) async {
    requests.add(options);
    final (status, body) = routes['${options.method} ${options.path}'] ?? (404, {'title': 'Not found'});
    return ResponseBody.fromString(
      jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

class MemoryStore extends SecureTokenStore {
  MemoryStore([this.token]);

  String? token;

  @override
  Future<String?> read() async => token;

  @override
  Future<void> write(String value) async => token = value;

  @override
  Future<void> clear() async => token = null;
}

Map<String, Object?> auth(String role) => {
      'accessToken': 'access',
      'accessTokenExpiresAt': '2030-01-01T00:00:00Z',
      'refreshToken': 'next',
      'user': {
        'id': 'u1',
        'email': 'person@test.local',
        'displayName': 'Test Person',
        'phone': null,
        'role': role,
        'isSuspended': false,
        'createdAt': '2026-01-01T00:00:00Z',
      },
    };

const business = {
  'id': 'b1',
  'categoryId': 2,
  'category': 'Home services',
  'name': 'Ubuntu Plumbing',
  'description': 'Geyser repairs.',
  'city': 'Gqeberha',
  'address': null,
  'phone': null,
  'email': null,
  'website': null,
  'openingHours': null,
  'status': 'Verified',
  'statusReason': null,
};

final base = <String, (int, Object?)>{
  'GET /api/v1/categories': (200, [
    {'id': 2, 'name': 'Home services', 'slug': 'home-services', 'isActive': true},
  ]),
  'GET /api/v1/businesses': (200, {
    'items': [business],
    'pageNumber': 1,
    'pageSize': 20,
    'total': 1,
  }),
};

Future<FakeApi> pumpApp(WidgetTester tester, {Map<String, (int, Object?)> routes = const {}, String? token, Size size = const Size(390, 844)}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final api = FakeApi({...base, ...routes});
  final dio = Dio(BaseOptions(baseUrl: 'http://test', contentType: Headers.jsonContentType))..httpClientAdapter = api;
  await tester.pumpWidget(
    ProviderScope(
      retry: (_, _) => null,
      overrides: [dioProvider.overrideWithValue(dio), secureTokenStoreProvider.overrideWithValue(MemoryStore(token))],
      child: const LocalConnectApp(),
    ),
  );
  await tester.pumpAndSettle();
  return api;
}

void main() {
  testWidgets('public discovery lists businesses from the API on a phone', (tester) async {
    await pumpApp(tester);

    expect(find.text('Discover what’s local.'), findsOneWidget);
    expect(find.text('Home services'), findsOneWidget);
    await tester.scrollUntilVisible(find.text('Ubuntu Plumbing'), 200, scrollable: find.byType(Scrollable).first);
    expect(find.text('Sign in'), findsOneWidget);
    expect(find.byType(NavigationBar), findsOneWidget);
  });

  testWidgets('shows an honest empty state and a navigation rail on desktop', (tester) async {
    await pumpApp(tester, size: const Size(1280, 800), routes: {
      'GET /api/v1/businesses': (200, {'items': <Object>[], 'pageNumber': 1, 'pageSize': 20, 'total': 0}),
    });

    expect(find.byType(NavigationRail), findsOneWidget);
    await tester.scrollUntilVisible(find.text('No verified businesses yet'), 200, scrollable: find.byType(Scrollable).first);
  });

  testWidgets('a failed load offers a retry', (tester) async {
    await pumpApp(tester, size: const Size(1280, 800), routes: {
      'GET /api/v1/businesses': (500, {'title': 'Something went wrong on our side.'}),
    });

    await tester.scrollUntilVisible(find.text('Try again'), 200, scrollable: find.byType(Scrollable).first);
    expect(find.text('Something went wrong on our side.'), findsOneWidget);
  });

  testWidgets('sign in validates, shows the server error, then opens the role home', (tester) async {
    final api = await pumpApp(tester, routes: {
      'POST /api/v1/auth/login': (401, {'title': 'Email or password is incorrect.'}),
      'GET /api/v1/business/dashboard': (200, {
        'business': null,
        'activeItems': 0,
        'newEnquiries': 0,
        'openEnquiries': 0,
        'draftQuotes': 0,
        'awaitingResponse': 0,
        'acceptedQuotes': 0,
        'acceptedValue': 0,
      }),
    });
    await tester.tap(find.text('Sign in'));
    await tester.pumpAndSettle();

    final submit = find.widgetWithText(FilledButton, 'Sign in');
    await tester.tap(submit);
    await tester.pumpAndSettle();
    expect(find.text('Email is required'), findsOneWidget);

    await tester.enterText(find.widgetWithText(TextFormField, 'Email'), 'person@test.local');
    await tester.enterText(find.widgetWithText(TextFormField, 'Password'), 'Correct-horse-1');
    await tester.tap(submit);
    await tester.pumpAndSettle();
    expect(find.text('Email or password is incorrect.'), findsOneWidget);

    api.routes['POST /api/v1/auth/login'] = (200, auth('BusinessOwner'));
    await tester.tap(submit);
    await tester.pumpAndSettle();
    expect(find.text('Set up your business profile'), findsOneWidget);
    expect(api.requests.last.headers['Authorization'], 'Bearer access');
  });

  testWidgets('a stored session is restored and the customer can accept a quotation', (tester) async {
    Map<String, Object?> quote(String status) => {
          'id': 'q1',
          'enquiryId': 'e1',
          'subject': 'Geyser burst',
          'businessName': 'Ubuntu Plumbing',
          'customerName': 'Test Person',
          'status': status,
          'total': 5000,
          'validUntil': '2030-01-01T00:00:00Z',
          'notes': null,
          'responseComment': null,
          'lines': [
            {'description': 'Geyser', 'quantity': 1, 'unitPrice': 5000, 'lineTotal': 5000},
          ],
        };
    final api = await pumpApp(tester, token: 'stored', routes: {
      'POST /api/v1/auth/refresh': (200, auth('Customer')),
      'GET /api/v1/quotes': (200, [quote('Sent')]),
    });
    await tester.tap(find.text('Quotes'));
    await tester.pumpAndSettle();
    expect(find.text('R 5,000.00'), findsWidgets);

    api.routes['POST /api/v1/quotes/q1/respond'] = (200, quote('Accepted'));
    api.routes['GET /api/v1/quotes'] = (200, [quote('Accepted')]);
    await tester.tap(find.text('Accept'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Confirm accept'));
    await tester.pumpAndSettle();

    expect(find.text('Accepted'), findsOneWidget);
    expect(api.requests.any((r) => r.path == '/api/v1/quotes/q1/respond' && (r.data as Map)['accept'] == true), isTrue);
  });

  testWidgets('an expired stored session falls back to signed out', (tester) async {
    await pumpApp(tester, token: 'stale', routes: {
      'POST /api/v1/auth/refresh': (401, {'title': 'Your session has expired. Sign in again.'}),
    });

    expect(find.text('Sign in'), findsOneWidget);
    expect(find.text('Discover what’s local.'), findsOneWidget);
  });
}
