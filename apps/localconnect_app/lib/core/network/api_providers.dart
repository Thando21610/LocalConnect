import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'api_client.dart';

final apiClientProvider = Provider<ApiClient>((ref) => ApiClient());

final apiHealthProvider = FutureProvider<bool>((ref) async {
  try {
    await ref.watch(apiClientProvider).dio.get<void>('/health/live');
    return true;
  } catch (_) {
    return false;
  }
});