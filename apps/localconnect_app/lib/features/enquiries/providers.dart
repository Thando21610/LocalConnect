import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../auth/session.dart';

/// Both sides use the same screens; only the collection URL differs by role.
String _prefix(Ref ref) =>
    ref.watch(sessionProvider.select((s) => s.user?.role)) == Role.businessOwner ? '/business' : '';

final inboxProvider = FutureProvider.autoDispose<List<EnquirySummary>>((ref) {
  ref.watch(userIdProvider);
  return ref.watch(apiClientProvider).many('${_prefix(ref)}/enquiries', EnquirySummary.fromJson);
});

final quotesProvider = FutureProvider.autoDispose<List<Quote>>((ref) {
  ref.watch(userIdProvider);
  return ref.watch(apiClientProvider).many('${_prefix(ref)}/quotes', Quote.fromJson);
});

final threadProvider = FutureProvider.autoDispose.family<EnquiryDetail, String>((ref, id) {
  ref.watch(userIdProvider);
  return ref.watch(apiClientProvider).one('/enquiries/$id', EnquiryDetail.fromJson);
});
