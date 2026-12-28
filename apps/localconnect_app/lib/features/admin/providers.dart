import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../auth/session.dart';

/// A cached admin request that is dropped when the account changes.
FutureProvider<T> _admin<T>(Future<T> Function(Ref ref) load) => FutureProvider.autoDispose<T>((ref) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return load(ref);
});

Future<Paged<T>> _paged<T>(Ref ref, String path, T Function(Json) parse, Map<String, dynamic> query) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return ref.watch(apiClientProvider).one(path, (j) => Paged.fromJson(j, parse), query: query);
}

final adminSummaryProvider = _admin((ref) => ref.watch(apiClientProvider).one('/admin/summary', AdminSummary.fromJson));
final adminReportsProvider = _admin((ref) => ref.watch(apiClientProvider).many('/admin/reports', Report.fromJson));
final adminCategoriesProvider = _admin((ref) => ref.watch(apiClientProvider).many('/admin/categories', Category.fromJson));
final adminAuditProvider = FutureProvider.autoDispose.family<List<AuditEntry>, int>((ref, page) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return ref.watch(apiClientProvider).many('/admin/audit', AuditEntry.fromJson, query: {'page': page});
});

typedef BusinessFilter = ({String? status, bool archived, String q, int? categoryId, int page});

final adminBusinessesProvider = FutureProvider.autoDispose.family<Paged<Business>, BusinessFilter>(
  (ref, f) => _paged(ref, '/admin/businesses', Business.fromJson, {
    'status': ?f.status,
    'categoryId': ?f.categoryId,
    if (f.q.isNotEmpty) 'q': f.q,
    'archived': f.archived,
    'page': f.page,
  }),
);

final adminBusinessProvider = FutureProvider.autoDispose.family<AdminBusinessDetail, String>((ref, id) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return ref.watch(apiClientProvider).one('/admin/businesses/$id', AdminBusinessDetail.fromJson);
});

typedef UserFilter = ({String q, String? role, String? state, int page});

final adminUsersProvider = FutureProvider.autoDispose.family<Paged<User>, UserFilter>(
  (ref, f) => _paged(ref, '/admin/users', User.fromJson, {'q': f.q, 'role': ?f.role, 'state': ?f.state, 'page': f.page}),
);

final adminUserProvider = FutureProvider.autoDispose.family<AdminUserDetail, String>((ref, id) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return ref.watch(apiClientProvider).one('/admin/users/$id', AdminUserDetail.fromJson);
});

typedef EnquiryFilter = ({String? status, String q, int page});

final adminEnquiriesProvider = FutureProvider.autoDispose.family<Paged<EnquirySummary>, EnquiryFilter>(
  (ref, f) => _paged(ref, '/admin/enquiries', EnquirySummary.fromJson, {'status': ?f.status, if (f.q.isNotEmpty) 'q': f.q, 'page': f.page}),
);

final adminEnquiryProvider = FutureProvider.autoDispose.family<EnquiryDetail, String>((ref, id) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return ref.watch(apiClientProvider).one('/admin/enquiries/$id', EnquiryDetail.fromJson);
});

final adminPlansProvider = _admin((ref) => ref.watch(apiClientProvider).many('/admin/billing/plans', Plan.fromJson));
final adminBillingSettingsProvider = _admin((ref) => ref.watch(apiClientProvider).one('/admin/billing/settings', BillingSettings.fromJson));

typedef PaymentFilter = ({String? status, int page});

final adminPaymentsProvider = FutureProvider.autoDispose.family<Paged<Payment>, PaymentFilter>(
  (ref, f) => _paged(ref, '/admin/billing/payments', Payment.fromJson, {'status': ?f.status, 'page': f.page}),
);

/// Every admin list is refetched after a change, since one action can affect several.
void reloadAdmin(WidgetRef ref) {
  for (final provider in [
    adminSummaryProvider,
    adminReportsProvider,
    adminCategoriesProvider,
    adminAuditProvider,
    adminBusinessesProvider,
    adminBusinessProvider,
    adminUsersProvider,
    adminUserProvider,
    adminEnquiriesProvider,
    adminEnquiryProvider,
    adminPlansProvider,
    adminBillingSettingsProvider,
    adminPaymentsProvider,
    categoriesProvider,
  ]) {
    ref.invalidate(provider);
  }
}
