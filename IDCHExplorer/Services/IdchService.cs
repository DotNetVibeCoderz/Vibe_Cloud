using System.Net.Http;
using System.Net.Http.Headers;
using Newtonsoft.Json;
using System.Text;

namespace IDCHExplorer.Services;

public class IdchService
{
    private readonly HttpClient _httpClient;
    private string? _apiKey;

    public IdchService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://api.idcloudhost.com/");
    }

    public void SetApiKey(string apiKey)
    {
        _apiKey = apiKey;
        _httpClient.DefaultRequestHeaders.Clear();
        _httpClient.DefaultRequestHeaders.Add("apikey", _apiKey);
    }

    public async Task<T?> GetAsync<T>(string endpoint)
    {
        try {
            var response = await _httpClient.GetAsync(endpoint);
            if (!response.IsSuccessStatusCode) return default;
            var content = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<T>(content);
        } catch { return default; }
    }

    public async Task<T?> PostAsync<T>(string endpoint, object? data = null)
    {
        try {
            var json = data != null ? JsonConvert.SerializeObject(data) : "{}";
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _httpClient.PostAsync(endpoint, content);
            var result = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<T>(result);
        } catch { return default; }
    }

    public async Task<bool> DeleteAsync(string endpoint)
    {
        try {
            var response = await _httpClient.DeleteAsync(endpoint);
            return response.IsSuccessStatusCode;
        } catch { return false; }
    }

    public async Task<T?> PatchAsync<T>(string endpoint, object data)
    {
        try {
            var json = JsonConvert.SerializeObject(data);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _httpClient.PatchAsync(endpoint, content);
            var result = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<T>(result);
        } catch { return default; }
    }

    public async Task<T?> PutAsync<T>(string endpoint, object data)
    {
        try {
            var json = JsonConvert.SerializeObject(data);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _httpClient.PutAsync(endpoint, content);
            var result = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<T>(result);
        } catch { return default; }
    }
}
