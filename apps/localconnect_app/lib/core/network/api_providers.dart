import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../storage/secure_token_store.dart';
import 'api_client.dart';

const _defaultApiBaseUrl =
    'https://localconnect-api-production-e545292a.up.railway.app';

final secureTokenStoreProvider = Provider<SecureTokenStore>(
  (ref) => SecureTokenStore(),
);

final apiClientProvider = Provider<ApiClient>((ref) {
  final tokenStore = ref.watch(secureTokenStoreProvider);
  final dio = Dio(
    BaseOptions(
      baseUrl: const String.fromEnvironment(
        'API_BASE_URL',
        defaultValue: _defaultApiBaseUrl,
      ),
      connectTimeout: const Duration(seconds: 15),
      receiveTimeout: const Duration(seconds: 20),
      sendTimeout: const Duration(seconds: 20),
      headers: const {
        'Accept': 'application/json',
        'Content-Type': 'application/json',
      },
    ),
  );

  dio.interceptors.add(
    InterceptorsWrapper(
      onRequest: (options, handler) async {
        try {
          final token = await tokenStore.readAccessToken();
          if (token != null && token.isNotEmpty) {
            options.headers['Authorization'] = 'Bearer $token';
          }
        } catch (_) {
          // Requests remain unauthenticated when no session is stored.
        }
        handler.next(options);
      },
    ),
  );

  return ApiClient(dio);
});

final apiHealthProvider = FutureProvider<bool>((ref) async {
  try {
    final response = await ref.watch(apiClientProvider).dio.get<void>(
      '/health/live',
    );
    return response.statusCode == 200;
  } on DioException {
    return false;
  }
});
