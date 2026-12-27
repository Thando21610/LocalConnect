import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// Persists the refresh token in platform secure storage. Access tokens stay in memory.
class SecureTokenStore {
  SecureTokenStore({FlutterSecureStorage? storage}) : _storage = storage ?? const FlutterSecureStorage();

  static const _refreshTokenKey = 'localconnect.refresh_token';
  final FlutterSecureStorage _storage;

  Future<String?> read() => _storage.read(key: _refreshTokenKey);

  Future<void> write(String token) => _storage.write(key: _refreshTokenKey, value: token);

  Future<void> clear() => _storage.delete(key: _refreshTokenKey);
}
