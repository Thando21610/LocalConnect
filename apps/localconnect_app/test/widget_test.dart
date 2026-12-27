import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:localconnect_app/app/localconnect_app.dart';
import 'package:localconnect_app/core/location.dart';
import 'package:localconnect_app/core/network/api_client.dart';
import 'package:localconnect_app/core/network/api_providers.dart';
import 'package:localconnect_app/core/storage/secure_token_store.dart';
import 'package:localconnect_app/features/billing/providers.dart';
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
  'GET /api/v1/categories': (
    200,
    [
      {'id': 2, 'name': 'Home services', 'slug': 'home-services', 'isActive': true},
    ],
  ),
  'GET /api/v1/businesses': (
    200,
    {
      'items': [business],
      'pageNumber': 1,
      'pageSize': 20,
      'total': 1,
    },
  ),
};

/// Test-only position. [position] null means the user refused.
class FakeLocation extends LocationService {
  FakeLocation([this.position]);

  final Position2D? position;
  int asked = 0;

  @override
  Future<Position2D> current() async {
    asked++;
    return position ?? (throw const ApiException('Location permission was not given. Search by town or area instead.'));
  }
}

Future<FakeApi> pumpApp(
  WidgetTester tester, {
  Map<String, (int, Object?)> routes = const {},
  String? token,
  Size size = const Size(390, 844),
  LocationService? location,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final api = FakeApi({...base, ...routes});
  final dio = Dio(BaseOptions(baseUrl: 'http://test', contentType: Headers.jsonContentType))..httpClientAdapter = api;
  await tester.pumpWidget(
    ProviderScope(
      retry: (_, _) => null,
      overrides: [
        dioProvider.overrideWithValue(dio),
        secureTokenStoreProvider.overrideWithValue(MemoryStore(token)),
        locationServiceProvider.overrideWithValue(location ?? FakeLocation()),
        proofPickerProvider.overrideWithValue(() async => (name: 'proof.pdf', bytes: utf8.encode('%PDF-1.4'))),
      ],
      child: const LocalConnectApp(),
    ),
  );
  await tester.pumpAndSettle();
  return api;
}

Map<String, Object?> page(List<Object> items) => {'items': items, 'pageNumber': 1, 'pageSize': 20, 'total': items.length};

Map<String, Object?> user(String id, String role, {bool suspended = false}) => {
  'id': id,
  'email': '$id@test.local',
  'displayName': 'User $id',
  'phone': null,
  'role': role,
  'isSuspended': suspended,
  'isDeleted': false,
  'createdAt': '2026-01-01T00:00:00Z',
};

Map<String, (int, Object?)> signedIn(String role, Map<String, (int, Object?)> routes) => {
  'POST /api/v1/auth/refresh': (200, auth(role)),
  ...routes,
};

/// Scrolls the page until [finder] is on screen, then taps it.
Future<void> tapOn(WidgetTester tester, Finder finder) async {
  if (finder.evaluate().isEmpty) {
    await tester.scrollUntilVisible(finder, 200, scrollable: find.byType(Scrollable).first);
  }
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('location is asked for only on tap, and a refusal keeps text search', (tester) async {
    final location = FakeLocation();
    final api = await pumpApp(tester, size: const Size(1280, 800), location: location);
    expect(location.asked, 0);

    await tapOn(tester, find.text('Near me'));

    expect(location.asked, 1);
    expect(find.textContaining('Search by town or area instead'), findsOneWidget);
    expect(api.requests.any((r) => r.path == '/api/v1/businesses/nearby'), isFalse);
    await tester.scrollUntilVisible(find.text('Ubuntu Plumbing'), 200, scrollable: find.byType(Scrollable).first);
  });

  testWidgets('near me posts the position and radius and shows distance', (tester) async {
    final api = await pumpApp(
      tester,
      size: const Size(1280, 800),
      location: FakeLocation((latitude: 1.5, longitude: 2.5)),
      routes: {
        'POST /api/v1/businesses/nearby': (
          200,
          page([
            {...business, 'distanceKm': 3.2},
          ]),
        ),
      },
    );

    await tapOn(tester, find.text('Near me'));
    await tapOn(tester, find.text('10 km'));

    final sent = api.requests.lastWhere((r) => r.path == '/api/v1/businesses/nearby');
    expect(sent.data, {'page': 1, 'latitude': 1.5, 'longitude': 2.5, 'radiusKm': 10});
    expect(sent.uri.query, isEmpty);
    await tester.scrollUntilVisible(find.textContaining('3.2 km away'), 200, scrollable: find.byType(Scrollable).first);
  });

  testWidgets('an unexpected response never shows exception text', (tester) async {
    await pumpApp(tester, size: const Size(1280, 800), routes: {'GET /api/v1/businesses': (200, 'garbage')});

    await tester.scrollUntilVisible(find.text('Try again'), 200, scrollable: find.byType(Scrollable).first);
    expect(find.text('Something went wrong. Please try again.'), findsOneWidget);
    expect(find.textContaining('type '), findsNothing);
  });

  testWidgets('the business inbox filters by status through the API and sends a reply', (tester) async {
    final summary = {
      'id': 'e1',
      'businessId': 'b1',
      'businessName': 'Ubuntu Plumbing',
      'customerName': 'A Customer',
      'subject': 'Geyser burst',
      'status': 'New',
      'createdAt': '2026-01-01T00:00:00Z',
      'updatedAt': '2026-01-01T00:00:00Z',
    };
    final detail = {'enquiry': summary, 'itemName': null, 'messages': <Object>[], 'quotes': <Object>[]};
    final api = await pumpApp(
      tester,
      token: 'stored',
      routes: signedIn('BusinessOwner', {
        'GET /api/v1/business/enquiries': (200, [summary]),
        'GET /api/v1/enquiries/e1': (200, detail),
        'POST /api/v1/enquiries/e1/messages': (200, detail),
      }),
    );
    await tapOn(tester, find.text('Inbox'));
    await tapOn(tester, find.widgetWithText(ChoiceChip, 'New'));
    expect(api.requests.last.queryParameters, {'status': 'New'});

    await tapOn(tester, find.text('Geyser burst'));
    await tapOn(tester, find.text('Reply'));
    await tester.enterText(find.widgetWithText(TextFormField, 'Message'), 'Thursday works.');
    await tapOn(tester, find.text('Send reply'));

    final sent = api.requests.lastWhere((r) => r.method == 'POST' && r.path == '/api/v1/enquiries/e1/messages');
    expect(sent.data, {'body': 'Thursday works.'});
    expect(find.byType(AlertDialog), findsNothing);
  });

  testWidgets('an administrator creates a user and deletes one with a reason', (tester) async {
    final api = await pumpApp(
      tester,
      token: 'stored',
      size: const Size(1280, 800),
      routes: signedIn('Admin', {
        'GET /api/v1/admin/summary': (
          200,
          {
            'users': 2,
            'pendingBusinesses': 0,
            'verifiedBusinesses': 0,
            'suspendedBusinesses': 0,
            'enquiries': 0,
            'quotes': 0,
            'openReports': 0,
          },
        ),
        'GET /api/v1/admin/businesses': (200, page([])),
        'GET /api/v1/admin/users': (200, page([user('u2', 'Customer')])),
        'GET /api/v1/admin/users/u2': (
          200,
          {'user': user('u2', 'Customer'), 'businessId': null, 'businessName': null, 'enquiries': 0, 'quotes': 0},
        ),
        'POST /api/v1/admin/users': (200, user('u3', 'Customer')),
        'POST /api/v1/admin/users/u2/delete': (204, null),
      }),
    );
    await tapOn(tester, find.text('Admin'));
    await tapOn(tester, find.widgetWithText(ChoiceChip, 'Users'));

    await tapOn(tester, find.text('Add user'));
    await tester.enterText(find.widgetWithText(TextFormField, 'Name'), 'New Person');
    await tester.enterText(find.widgetWithText(TextFormField, 'Email'), 'new@test.local');
    await tester.enterText(find.widgetWithText(TextFormField, 'Temporary password'), 'Temporary-pass-1');
    await tapOn(tester, find.text('Save user'));
    final created = api.requests.lastWhere((r) => r.method == 'POST' && r.path == '/api/v1/admin/users');
    expect((created.data as Map)['role'], 'Customer');

    await tapOn(tester, find.text('User u2'));
    await tapOn(tester, find.text('Delete user'));
    await tapOn(tester, find.text('Confirm'));
    expect(api.requests.any((r) => r.path == '/api/v1/admin/users/u2/delete'), isFalse, reason: 'a reason is required');
    await tester.enterText(find.widgetWithText(TextFormField, 'Reason'), 'Test cleanup');
    await tapOn(tester, find.text('Confirm'));
    expect(api.requests.any((r) => r.path == '/api/v1/admin/users/u2/delete'), isTrue);
  });

  testWidgets('billing says when EFT is not set up, and uploads proof when it is', (tester) async {
    Map<String, Object?> overview(bool configured, List<Object> payments) => {
      'settings': {
        'configured': configured,
        'accountName': configured ? 'TEST ONLY' : null,
        'bankName': configured ? 'Test Bank' : null,
        'accountNumber': configured ? '0000' : null,
        'branchCode': configured ? '000' : null,
        'instructions': null,
        'freeItemLimit': null,
      },
      'plans': <Object>[],
      'entitlements': {'maxCatalogueItems': null, 'catalogueItems': 0, 'featured': false},
      'subscriptions': <Object>[],
      'payments': payments,
    };
    final api = await pumpApp(
      tester,
      token: 'stored',
      size: const Size(1280, 800),
      routes: signedIn('BusinessOwner', {
        'GET /api/v1/business/dashboard': (
          200,
          {
            'business': business,
            'activeItems': 0,
            'newEnquiries': 0,
            'openEnquiries': 0,
            'draftQuotes': 0,
            'awaitingResponse': 0,
            'acceptedQuotes': 0,
            'acceptedValue': 0,
          },
        ),
        'GET /api/v1/business/billing': (200, overview(false, [])),
        'POST /api/v1/business/billing/payments/p1/proof': (200, <String, Object>{}),
      }),
    );
    await tapOn(tester, find.text('BizAssist'));
    await tapOn(tester, find.text('Subscription'));
    expect(find.text('EFT payments are not set up yet'), findsOneWidget);

    api.routes['GET /api/v1/business/billing'] = (
      200,
      overview(true, [
        {
          'id': 'p1',
          'businessId': 'b1',
          'businessName': 'Ubuntu Plumbing',
          'reference': 'LC-TEST2345',
          'planName': 'Test plan',
          'amountZar': 1,
          'periodDays': 30,
          'status': 'AwaitingProof',
          'proofFileName': null,
          'createdAt': '2026-01-01T00:00:00Z',
          'submittedAt': null,
          'reviewedAt': null,
          'reviewNote': null,
        },
      ]),
    );
    await tapOn(tester, find.byTooltip('Refresh'));
    expect(find.text('Reference: LC-TEST2345'), findsOneWidget);
    await tapOn(tester, find.text('Upload proof of payment'));
    final upload = api.requests.lastWhere((r) => r.path.endsWith('/proof'));
    expect(upload.data, {'fileName': 'proof.pdf', 'contentBase64': base64Encode(utf8.encode('%PDF-1.4'))});
  });

  testWidgets('public discovery lists businesses from the API on a phone', (tester) async {
    await pumpApp(tester);

    expect(find.text('Discover what’s local.'), findsOneWidget);
    expect(find.text('Home services'), findsOneWidget);
    await tester.scrollUntilVisible(find.text('Ubuntu Plumbing'), 200, scrollable: find.byType(Scrollable).first);
    expect(find.text('Sign in'), findsOneWidget);
    expect(find.byType(NavigationBar), findsOneWidget);
  });

  testWidgets('shows an honest empty state and a navigation rail on desktop', (tester) async {
    await pumpApp(
      tester,
      size: const Size(1280, 800),
      routes: {
        'GET /api/v1/businesses': (200, {'items': <Object>[], 'pageNumber': 1, 'pageSize': 20, 'total': 0}),
      },
    );

    expect(find.byType(NavigationRail), findsOneWidget);
    await tester.scrollUntilVisible(find.text('No verified businesses yet'), 200, scrollable: find.byType(Scrollable).first);
  });

  testWidgets('a failed load offers a retry', (tester) async {
    await pumpApp(
      tester,
      size: const Size(1280, 800),
      routes: {
        'GET /api/v1/businesses': (500, {'title': 'Something went wrong on our side.'}),
      },
    );

    await tester.scrollUntilVisible(find.text('Try again'), 200, scrollable: find.byType(Scrollable).first);
    expect(find.text('Something went wrong on our side.'), findsOneWidget);
  });

  testWidgets('sign in validates, shows the server error, then opens the role home', (tester) async {
    final api = await pumpApp(
      tester,
      routes: {
        'POST /api/v1/auth/login': (401, {'title': 'Email or password is incorrect.'}),
        'GET /api/v1/business/dashboard': (
          200,
          {
            'business': null,
            'activeItems': 0,
            'newEnquiries': 0,
            'openEnquiries': 0,
            'draftQuotes': 0,
            'awaitingResponse': 0,
            'acceptedQuotes': 0,
            'acceptedValue': 0,
          },
        ),
      },
    );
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
    final api = await pumpApp(
      tester,
      token: 'stored',
      routes: {
        'POST /api/v1/auth/refresh': (200, auth('Customer')),
        'GET /api/v1/quotes': (200, [quote('Sent')]),
      },
    );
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
    await pumpApp(
      tester,
      token: 'stale',
      routes: {
        'POST /api/v1/auth/refresh': (401, {'title': 'Your session has expired. Sign in again.'}),
      },
    );

    expect(find.text('Sign in'), findsOneWidget);
    expect(find.text('Discover what’s local.'), findsOneWidget);
  });
}
