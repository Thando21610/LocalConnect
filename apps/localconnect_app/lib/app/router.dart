import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../core/models.dart';
import '../features/account/account_page.dart';
import '../features/admin/admin_page.dart';
import '../features/admin/business_admin.dart';
import '../features/admin/user_admin.dart';
import '../features/assistant/assistant_page.dart';
import '../features/auth/auth_page.dart';
import '../features/auth/session.dart';
import '../features/billing/billing_page.dart';
import '../features/business/catalogue_page.dart';
import '../features/business/dashboard_page.dart';
import '../features/business/profile_form_page.dart';
import '../features/business/quote_editor_page.dart';
import '../features/discovery/presentation/business_page.dart';
import '../features/discovery/presentation/home_page.dart';
import '../features/enquiries/inbox_page.dart';
import '../features/enquiries/quotes_page.dart';
import '../features/enquiries/thread_page.dart';
import '../features/saved/saved_page.dart';
import 'shell.dart';

/// Which role may open a path. The API enforces the same rules; this only avoids dead ends.
String? _guard(Session session, Uri uri) {
  if (session.loading) {
    return null;
  }
  final path = uri.path;
  final role = session.user?.role;
  if (path == '/signin') {
    if (role == null) { return null; }
    final next = uri.queryParameters['next'];
    if (next != null && next.startsWith('/') && !next.startsWith('//')) {
      return next;
    }
    return switch (role) { Role.customer => '/', Role.businessOwner => '/biz', Role.admin => '/admin' };
  }
  final Role? needed = path.startsWith('/biz')
      ? Role.businessOwner
      : path.startsWith('/admin')
          ? Role.admin
          : path == '/saved'
              ? Role.customer
              : null;
  final signedInOnly = needed != null || path == '/account' || path == '/assistant' || path.startsWith('/enquiries') || path == '/quotes';
  if (signedInOnly && role == null) { return Uri(path: '/signin', queryParameters: {'next': '$uri'}).toString(); }
  if (needed != null && role != needed) { return '/'; }
  return null;
}

final routerProvider = Provider<GoRouter>((ref) {
  final refresh = ValueNotifier(0);
  ref.listen(sessionProvider, (_, _) => refresh.value++);
  final router = GoRouter(
    refreshListenable: refresh,
    redirect: (context, state) => _guard(ref.read(sessionProvider), state.uri),
    routes: [
      ShellRoute(
        builder: (context, state, child) => AppShell(location: state.uri.path, child: child),
        routes: [
          GoRoute(path: '/', builder: (_, _) => const HomePage()),
          GoRoute(path: '/businesses/:id', builder: (_, s) => BusinessPage(id: s.pathParameters['id']!)),
          GoRoute(path: '/signin', builder: (_, _) => const AuthPage()),
          GoRoute(path: '/account', builder: (_, _) => const AccountPage()),
          GoRoute(path: '/saved', builder: (_, _) => const SavedPage()),
          GoRoute(path: '/enquiries', builder: (_, _) => const InboxPage()),
          GoRoute(path: '/enquiries/:id', builder: (_, s) => ThreadPage(id: s.pathParameters['id']!)),
          GoRoute(path: '/quotes', builder: (_, _) => const QuotesPage()),
          GoRoute(path: '/biz', builder: (_, _) => const DashboardPage()),
          GoRoute(path: '/biz/profile', builder: (_, _) => const ProfileFormPage()),
          GoRoute(path: '/biz/catalogue', builder: (_, _) => const CataloguePage()),
          GoRoute(path: '/biz/enquiries', builder: (_, _) => const InboxPage()),
          GoRoute(path: '/biz/quotes', builder: (_, _) => const QuotesPage()),
          GoRoute(
            path: '/biz/quote',
            builder: (_, s) => QuoteEditorPage(
              enquiryId: s.uri.queryParameters['enquiry']!,
              quoteId: s.uri.queryParameters['quote'],
            ),
          ),
          GoRoute(path: '/biz/billing', builder: (_, _) => const BillingPage()),
          GoRoute(path: '/assistant', builder: (_, _) => const AssistantPage()),
          GoRoute(path: '/admin', builder: (_, s) => AdminPage(section: s.uri.queryParameters['section'])),
          GoRoute(path: '/admin/users/:id', builder: (_, s) => AdminUserPage(id: s.pathParameters['id']!)),
          GoRoute(path: '/admin/businesses/:id', builder: (_, s) => AdminBusinessPage(id: s.pathParameters['id']!)),
        ],
      ),
    ],
  );
  ref.onDispose(() {
    router.dispose();
    refresh.dispose();
  });
  return router;
});
