import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models.dart';
import '../storage/secure_token_store.dart';
import 'api_client.dart';

const apiBaseUrl = String.fromEnvironment(
  'API_BASE_URL',
  defaultValue: 'https://localconnect-api-production-e545292a.up.railway.app',
);

final secureTokenStoreProvider = Provider<SecureTokenStore>((ref) => SecureTokenStore());

final dioProvider = Provider<Dio>(
  (ref) => Dio(
    BaseOptions(
      baseUrl: apiBaseUrl,
      connectTimeout: const Duration(seconds: 15),
      receiveTimeout: const Duration(seconds: 20),
      headers: const {'Accept': 'application/json'},
      contentType: Headers.jsonContentType,
    ),
  ),
);

final apiClientProvider = Provider<ApiClient>(
  (ref) => ApiClient(ref.watch(dioProvider), ref.watch(secureTokenStoreProvider)),
);

final categoriesProvider = FutureProvider<List<Category>>(
  (ref) => ref.watch(apiClientProvider).many('/categories', Category.fromJson),
);
