import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../auth/session.dart';

final dashboardProvider = FutureProvider.autoDispose<Dashboard>((ref) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 20));
  return ref.watch(apiClientProvider).one('/business/dashboard', Dashboard.fromJson);
});

final itemsProvider = FutureProvider.autoDispose<List<Item>>((ref) {
  ref.watch(userIdProvider);
  refreshWhileVisible(ref, interval: const Duration(seconds: 30));
  return ref.watch(apiClientProvider).many('/business/items', Item.fromJson);
});
