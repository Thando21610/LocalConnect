import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../auth/session.dart';

/// Both sides use the same screens; only the collection URL differs by role.
String _prefix(Ref ref) =>
    ref.watch(sessionProvider.select((s) => s.user?.role)) == Role.businessOwner ? '/business' : '';

/// The status chip selected in the inbox; null shows everything.
class InboxFilter extends Notifier<String?> {
  @override
  String? build() {
    ref.watch(userIdProvider);
    return null;
  }

  void select(String? status) => state = status;
}

final inboxFilterProvider = NotifierProvider<InboxFilter, String?>(InboxFilter.new);

final inboxProvider = FutureProvider.autoDispose<List<EnquirySummary>>((ref) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 15));
  final prefix = _prefix(ref);
  // The business endpoint filters on the server; a customer's short list is filtered on screen.
  final status = prefix.isEmpty ? null : ref.watch(inboxFilterProvider);
  return ref.watch(apiClientProvider).many('$prefix/enquiries', EnquirySummary.fromJson, query: {'status': ?status});
});

final quotesProvider = FutureProvider.autoDispose<List<Quote>>((ref) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return ref.watch(apiClientProvider).many('${_prefix(ref)}/quotes', Quote.fromJson);
});

final threadProvider = FutureProvider.autoDispose.family<EnquiryDetail, String>((ref, id) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 10));
  return ref.watch(apiClientProvider).one('/enquiries/$id', EnquiryDetail.fromJson);
});
