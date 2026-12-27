import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/network/api_providers.dart';

class Session {
  const Session({this.user, this.loading = false});

  final User? user;
  final bool loading;
}

class SessionController extends Notifier<Session> {
  ApiClient get _api => ref.read(apiClientProvider);

  @override
  Session build() {
    _api.onSessionExpired = () => state = const Session();
    unawaited(_restore());
    return const Session(loading: true);
  }

  Future<void> _restore() async {
    User? user;
    try {
      user = await _api.restore();
    } catch (_) {
      // Offline at start-up: keep the stored token and browse signed out.
    }
    state = Session(user: user);
  }

  Future<void> signIn(String email, String password) async {
    final data = await _api.post('/auth/login', {'email': email, 'password': password});
    state = Session(user: await _api.accept(data as Json));
  }

  Future<void> register(Map<String, String> values) async {
    final data = await _api.post('/auth/register', values);
    state = Session(user: await _api.accept(data as Json));
  }

  Future<void> signOut() async {
    try {
      final token = await _api.store.read();
      if (token != null) {
        await _api.post('/auth/logout', {'refreshToken': token});
      }
    } on ApiException {
      // The local session is discarded regardless.
    }
    await _api.clear();
    state = const Session();
  }

  Future<void> updateProfile(String displayName, String phone) async {
    final data = await _api.put('/auth/me', {'displayName': displayName, 'phone': phone});
    state = Session(user: User.fromJson(data as Json));
  }

  Future<void> changePassword(String current, String next) async {
    final data = await _api.post('/auth/me/password', {'currentPassword': current, 'newPassword': next});
    state = Session(user: await _api.accept(data as Json));
  }
}

final sessionProvider = NotifierProvider<SessionController, Session>(SessionController.new);

/// The signed-in user's id. Data providers watch this so one account never sees another's cache.
final userIdProvider = Provider<String?>((ref) => ref.watch(sessionProvider).user?.id);
