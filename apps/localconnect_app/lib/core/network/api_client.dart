import 'dart:async';

import 'package:dio/dio.dart';

import '../models.dart';
import '../storage/secure_token_store.dart';

class ApiException implements Exception {
  const ApiException(this.message, {this.status, this.fields = const {}});

  factory ApiException.from(DioException error) {
    final response = error.response;
    if (response == null) {
      return const ApiException('Could not reach LocalConnect. Check your connection and try again.');
    }
    final data = response.data;
    final errors = data is Map ? data['errors'] : null;
    final title = data is Map ? data['title'] as String? : null;
    return ApiException(
      response.statusCode == 429 ? 'Too many requests. Wait a minute and try again.' : title ?? 'The request failed.',
      status: response.statusCode,
      fields: errors is Map
          ? {for (final e in errors.entries) e.key as String: (e.value as List).join(' ')}
          : const {},
    );
  }

  final String message;
  final int? status;
  final Map<String, String> fields;

  @override
  String toString() => fields.isEmpty ? message : fields.values.join('\n');
}

/// HTTP access to the LocalConnect API, including access-token renewal.
class ApiClient {
  ApiClient(this.dio, this.store) {
    dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: (options, handler) {
          if (_accessToken != null) { options.headers['Authorization'] = 'Bearer $_accessToken'; }
          handler.next(options);
        },
        onError: (error, handler) async {
          final options = error.requestOptions;
          final retryable = error.response?.statusCode == 401 &&
              options.extra['retried'] != true &&
              !const ['/api/v1/auth/login', '/api/v1/auth/register', '/api/v1/auth/refresh'].contains(options.path);
          if (!retryable || _accessToken == null) {
            return handler.next(error);
          }
          try {
            if (await restore() == null) { return handler.next(error); }
            options.extra['retried'] = true;
            handler.resolve(await dio.fetch<dynamic>(options));
          } on DioException catch (retryError) {
            handler.next(retryError);
          } on ApiException {
            handler.next(error);
          }
        },
      ),
    );
  }

  final Dio dio;
  final SecureTokenStore store;
  String? _accessToken;
  Future<User?>? _refreshing;

  /// Called when the server rejects the stored session.
  void Function()? onSessionExpired;

  Future<User> accept(Json auth) async {
    _accessToken = auth['accessToken'] as String;
    await store.write(auth['refreshToken'] as String);
    return User.fromJson(auth['user'] as Json);
  }

  /// Exchanges the stored refresh token for a new session. Concurrent callers share one request
  /// because a refresh token can only be used once.
  Future<User?> restore() => _refreshing ??= _restore().whenComplete(() => _refreshing = null);

  Future<User?> _restore() async {
    String? token;
    try {
      token = await store.read();
    } catch (_) {
      return null; // Secure storage is unavailable; behave as signed out.
    }
    if (token == null) { return null; }
    try {
      final response = await dio.post<Json>('/api/v1/auth/refresh', data: {'refreshToken': token});
      return await accept(response.data!);
    } on DioException catch (error) {
      final status = error.response?.statusCode;
      if (status == 401 || status == 403) {
        await clear();
        onSessionExpired?.call();
        return null;
      }
      throw ApiException.from(error);
    }
  }

  Future<void> clear() async {
    _accessToken = null;
    await store.clear();
  }

  Future<dynamic> send(String method, String path, {Object? body, Map<String, dynamic>? query}) async {
    try {
      final response = await dio.request<dynamic>(
        '/api/v1$path',
        data: body,
        queryParameters: query,
        options: Options(method: method),
      );
      return response.data;
    } on DioException catch (error) {
      throw ApiException.from(error);
    }
  }

  Future<T> one<T>(String path, T Function(Json) parse, {Map<String, dynamic>? query}) async =>
      parse(await send('GET', path, query: query) as Json);

  Future<List<T>> many<T>(String path, T Function(Json) parse, {Map<String, dynamic>? query}) async =>
      [for (final item in await send('GET', path, query: query) as List) parse(item as Json)];

  Future<dynamic> get(String path) => send('GET', path);
  Future<dynamic> post(String path, [Object? body]) => send('POST', path, body: body ?? const <String, dynamic>{});
  Future<dynamic> put(String path, [Object? body]) => send('PUT', path, body: body ?? const <String, dynamic>{});
  Future<dynamic> delete(String path) => send('DELETE', path);
}
